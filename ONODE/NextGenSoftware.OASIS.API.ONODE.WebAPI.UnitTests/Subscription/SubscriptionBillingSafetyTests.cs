using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Stripe;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>Checkout, billing portal and plan replies: nothing is left reserved after a refusal, return sites are limited, provider text stays out of replies.</summary>
public sealed class SubscriptionBillingSafetyTests
{
    private static readonly Guid User = Guid.NewGuid();

    private static IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["STRIPE_SECRET_KEY"] = "sk_test_unit_fixture", ["STRIPE_PRICE_SILVER"] = "price_silver_fixture",
        ["STRIPE_RETURN_ORIGINS"] = "https://portal.example"
    }).Build();

    private static void SignIn(ControllerBase controller)
    {
        var avatar = new Mock<IAvatar>(); avatar.Setup(a => a.Id).Returns(User);
        var context = new DefaultHttpContext();
        context.Items["Avatar"] = avatar.Object;
        context.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            new[] { new System.Security.Claims.Claim("sub", User.ToString()) }, "Bearer"));
        controller.ControllerContext = new ControllerContext { HttpContext = context };
    }

    /// <summary>A checkout journal that behaves like the real one: one active reservation per avatar until it is closed or released.</summary>
    private sealed class Journal
    {
        public readonly Mock<ISubscriptionBillingRepository> Billing = new();
        public readonly Mock<ISubscriptionCheckoutJournal> Mock;
        public string? Active; public int Begun; public int Released;
        public Journal()
        {
            Mock = Billing.As<ISubscriptionCheckoutJournal>();
            Mock.Setup(j => j.GetPendingCheckoutsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Active == null ? Array.Empty<PendingSubscriptionCheckout>()
                    : new[] { new PendingSubscriptionCheckout(Active, "silver", DateTime.UtcNow, null!) });
            Mock.Setup(j => j.BeginCheckoutAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            {
                if (Active != null) throw new CheckoutReservationException("CHECKOUT_ALREADY_PENDING", "pending");
                Begun++; return Active = Guid.NewGuid().ToString("D");
            });
            Mock.Setup(j => j.RecordCheckoutSessionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            Mock.Setup(j => j.ReleaseCheckoutAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback(() => { Active = null; Released++; }).Returns(Task.CompletedTask);
        }
    }

    private sealed class StripeStub : HttpMessageHandler
    {
        public HttpStatusCode Status = HttpStatusCode.BadRequest; public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            string json = Status == HttpStatusCode.OK
                ? "{\"id\":\"cs_test_ok\",\"object\":\"checkout.session\",\"url\":\"https://checkout.stripe.com/c/pay/cs_test_ok\"}"
                : "{\"error\":{\"type\":\"invalid_request_error\",\"message\":\"Invalid email address: not-an-email\"}}";
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class TestController(IConfiguration configuration, ISubscriptionService service, ISubscriptionBillingRepository billing, HttpMessageHandler handler)
        : SubscriptionController(configuration, service, billingRepository: billing, logger: NullLogger<SubscriptionController>.Instance)
    {
        protected override IStripeClient StripeClient() => new StripeClient("sk_test_unit_fixture", httpClient: new SystemNetHttpClient(new HttpClient(handler), maxNetworkRetries: 0));
    }

    private static (TestController Controller, Journal Journal, StripeStub Stripe) Checkout()
    {
        var journal = new Journal(); var stripe = new StripeStub();
        var service = new Mock<ISubscriptionService>();
        var controller = new TestController(Config(), service.Object, journal.Billing.Object, stripe);
        SignIn(controller);
        return (controller, journal, stripe);
    }

    [Fact]
    public async Task ARefusedStripeCheckoutLeavesNoReservationAndTheNextCheckoutProceeds()
    {
        var (controller, journal, stripe) = Checkout();
        var first = await controller.CreateCheckoutSession(new SubscriptionController.CreateCheckoutSessionRequest { PlanId = "silver" });
        first.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(502);
        journal.Active.Should().BeNull();
        journal.Released.Should().Be(1);

        stripe.Status = HttpStatusCode.OK;
        var second = await controller.CreateCheckoutSession(new SubscriptionController.CreateCheckoutSessionRequest { PlanId = "silver" });
        second.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task ARefusedCheckoutReplyDoesNotRepeatTheProvidersText()
    {
        var (controller, _, _) = Checkout();
        var reply = await controller.CreateCheckoutSession(new SubscriptionController.CreateCheckoutSessionRequest { PlanId = "silver" });
        System.Text.Json.JsonSerializer.Serialize(((ObjectResult)reply).Value).Should().NotContain("not-an-email");
    }

    [Theory]
    [InlineData("https://evil.example/landing", null)]
    [InlineData(null, "https://evil.example/cancel")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("https://portal.example@evil.example/", null)]
    public async Task CheckoutReturnUrlsOutsideTheAllowedSitesAreRefusedBeforeAnythingIsReserved(string? success, string? cancel)
    {
        var (controller, journal, stripe) = Checkout();
        var reply = await controller.CreateCheckoutSession(new SubscriptionController.CreateCheckoutSessionRequest { PlanId = "silver", SuccessUrl = success, CancelUrl = cancel });
        reply.Should().BeOfType<BadRequestObjectResult>();
        journal.Begun.Should().Be(0);
        stripe.Calls.Should().Be(0);
    }

    [Fact]
    public async Task AMalformedCustomerEmailIsRefusedBeforeAnythingIsReserved()
    {
        var (controller, journal, stripe) = Checkout();
        var reply = await controller.CreateCheckoutSession(new SubscriptionController.CreateCheckoutSessionRequest { PlanId = "silver", CustomerEmail = "not-an-email" });
        reply.Should().BeOfType<BadRequestObjectResult>();
        journal.Begun.Should().Be(0);
        stripe.Calls.Should().Be(0);
    }

    [Fact]
    public async Task CheckoutReturnUrlsOnAnAllowedSiteAreAccepted()
    {
        var (controller, _, stripe) = Checkout();
        stripe.Status = HttpStatusCode.OK;
        (await controller.CreateCheckoutSession(new SubscriptionController.CreateCheckoutSessionRequest
        { PlanId = "silver", SuccessUrl = "https://portal.example/done", CancelUrl = "https://portal.example/plans", CustomerEmail = "buyer@example.com" }))
            .Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task TheBillingPortalOnlyReturnsToAnAllowedSite()
    {
        var service = new Mock<ISubscriptionService>();
        service.Setup(s => s.GetSubscriptionAsync(User.ToString())).ReturnsAsync(new SubscriptionRecord { StripeCustomerId = "cus_owned" });
        var portal = new Mock<ISubscriptionBillingPortal>();
        var controller = new SubscriptionController(Config(), service.Object, billingPortal: portal.Object);
        SignIn(controller);
        (await controller.CreateBillingPortal(new() { ReturnUrl = "https://evil.example/back" })).Should().BeOfType<BadRequestObjectResult>();
        portal.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ABillingPortalFailureDoesNotRepeatTheProvidersText()
    {
        var service = new Mock<ISubscriptionService>();
        service.Setup(s => s.GetSubscriptionAsync(User.ToString())).ReturnsAsync(new SubscriptionRecord { StripeCustomerId = "cus_owned" });
        var portal = new Mock<ISubscriptionBillingPortal>();
        portal.Setup(p => p.CreateAsync(It.IsAny<SubscriptionRecord>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new StripeException("No such customer: cus_owned"));
        var controller = new SubscriptionController(Config(), service.Object, billingPortal: portal.Object);
        SignIn(controller);
        var reply = await controller.CreateBillingPortal(new() { ReturnUrl = "https://portal.example/subscription" });
        System.Text.Json.JsonSerializer.Serialize(((ObjectResult)reply).Value).Should().NotContain("cus_owned").And.NotContain("No such customer");
    }

    [Fact]
    public async Task APlansFailureDoesNotRepeatTheProvidersText()
    {
        var prices = new Mock<ISubscriptionPlanPriceReader>();
        prices.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new StripeException("No such price: price_x"));
        var controller = new SubscriptionController(Config(), new Mock<ISubscriptionService>().Object, planCatalogue: new SubscriptionPlanCatalogue(prices.Object));
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        var reply = await controller.GetPlans();
        reply.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(503);
        System.Text.Json.JsonSerializer.Serialize(((ObjectResult)reply).Value).Should().NotContain("price_x").And.NotContain("No such price");
    }

    [Fact]
    public async Task APaymentCheckFailureDuringOverageConsentDoesNotRepeatTheProvidersText()
    {
        var record = new SubscriptionRecord { UserId = User.ToString(), PlanId = "silver", Status = "active", StripeCustomerId = "cus_owned", StripeSubscriptionId = "sub_owned" };
        var service = new Mock<ISubscriptionService>();
        service.Setup(s => s.GetSubscriptionAsync(User.ToString())).ReturnsAsync(record);
        var gateway = new Mock<IPaidOverageGateway>();
        gateway.Setup(g => g.VerifyPaymentReadyAsync(record, It.IsAny<CancellationToken>())).ThrowsAsync(new StripeException("Your card was declined (card_declined_xyz)"));
        var controller = new SubscriptionController(Config(), service.Object, billingRepository: new Mock<ISubscriptionBillingRepository>().Object, overageGateway: gateway.Object);
        SignIn(controller);
        var pricing = PaidOveragePricing.Load();
        var reply = await controller.TogglePayAsYouGo(new() { Enabled = true, PricingVersion = pricing.Version, PricingSha256 = pricing.PricingSha256, MonthlyLimitUsd = 50 });
        System.Text.Json.JsonSerializer.Serialize(((ObjectResult)reply).Value).Should().NotContain("card_declined_xyz");
    }

    [Fact]
    public async Task OverageConsentIsRefusedWhileAFailedStatementBlocksTheSubscriber()
    {
        var record = new SubscriptionRecord { UserId = User.ToString(), PlanId = "silver", Status = "active", StripeCustomerId = "cus_owned", StripeSubscriptionId = "sub_owned", OveragePaymentBlocked = true };
        var service = new Mock<ISubscriptionService>();
        service.Setup(s => s.GetSubscriptionAsync(User.ToString())).ReturnsAsync(record);
        var billing = new Mock<ISubscriptionBillingRepository>();
        var gateway = new Mock<IPaidOverageGateway>();
        var controller = new SubscriptionController(Config(), service.Object, billingRepository: billing.Object, overageGateway: gateway.Object);
        SignIn(controller);
        var pricing = PaidOveragePricing.Load();
        (await controller.TogglePayAsYouGo(new() { Enabled = true, PricingVersion = pricing.Version, PricingSha256 = pricing.PricingSha256, MonthlyLimitUsd = 50 }))
            .Should().BeOfType<ConflictObjectResult>();
        billing.Verify(b => b.SetPaidOverageConsentAsync(It.IsAny<string>(), It.IsAny<PersonalBillingPayerSnapshot>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SwitchingPlansNeverClearsTheOveragePaymentBlock()
    {
        var billing = new Mock<ISubscriptionBillingRepository>();
        billing.Setup(b => b.GetSubscriptionAsync(User.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(new SubscriptionRecord { UserId = User.ToString(), PlanId = "silver", OveragePaymentBlocked = true });
        SubscriptionRecord? saved = null;
        billing.Setup(b => b.SaveSubscriptionAsync(It.IsAny<SubscriptionRecord>(), It.IsAny<CancellationToken>())).Callback<SubscriptionRecord, CancellationToken>((r, _) => saved = r).Returns(Task.CompletedTask);
        var service = new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.SubscriptionService(NullLogger<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.SubscriptionService>.Instance, new Mock<ISubscriptionUsageRepository>().Object, billing.Object);
        await service.UpsertSubscriptionAsync(new SubscriptionRecord { UserId = User.ToString(), PlanId = "free", Status = "active" });
        saved!.OveragePaymentBlocked.Should().BeTrue();
    }

    [Fact]
    public async Task AFailedPriceLookupIsRememberedBrieflyInsteadOfRepeatedForEveryCaller()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["STRIPE_SECRET_KEY"] = "sk_test_failure_cache", ["STRIPE_PRICE_BRONZE"] = "price_bronze" }).Build();
        var transport = new StripeStub();
        var reader = new StripeSubscriptionPlanPriceReader(configuration,
            key => new StripeClient(key, httpClient: new SystemNetHttpClient(new HttpClient(transport), maxNetworkRetries: 0)), TimeProvider.System);
        for (int i = 0; i < 5; i++) await Assert.ThrowsAnyAsync<Exception>(() => reader.GetAsync("bronze", CancellationToken.None));
        transport.Calls.Should().Be(1);
    }
}

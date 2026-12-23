using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;
using Xunit;

/// <summary>A refunded or charged-back card payment is recorded on its OLAND order instead of leaving the buyer's NFT unmarked.</summary>
public sealed class OLandPaymentReversalTests
{
    private const string Secret = "whsec_oland_test";

    private static async Task<(OLandCommerceContractTests.Fixture F, OLandOrder Order)> PaidOrder()
    {
        var f = new OLandCommerceContractTests.Fixture();
        var order = await f.Service.Quote(f.Actor, Guid.NewGuid().ToString("D"), f.Request(), default);
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync(("paid", "stripe:cs_test_order", f.Now));
        await f.Service.Status(f.Actor, order.Id, default);
        f.Payments.Setup(p => p.OrderIdForPayment("pi_test_1", It.IsAny<CancellationToken>())).ReturnsAsync(order.Id);
        return (f, order);
    }

    [Fact]
    public async Task ARefundedPaymentMovesThePaidOrderToRefundedAndStopsFurtherMinting()
    {
        var (f, order) = await PaidOrder();
        var result = await f.Service.PaymentReversed("pi_test_1", "refunded", default);
        Assert.Equal("refunded", result.State);
        Assert.Empty(await f.Store.PendingMint(default));
        await Assert.ThrowsAsync<OLandCommerceException>(() => f.Service.Fulfil(f.Actor, order.Id, default));
    }

    [Fact]
    public async Task ADisputedPaymentIsFlaggedAndALostDisputeBecomesRefunded()
    {
        var (f, order) = await PaidOrder();
        Assert.Equal("disputed", (await f.Service.PaymentReversed("pi_test_1", "disputed", default)).State);
        Assert.Equal("refunded", (await f.Service.PaymentReversed("pi_test_1", "refunded", default)).State);
        Assert.Equal("refunded", (await f.Service.PaymentReversed("pi_test_1", "disputed", default)).State);
    }

    [Fact]
    public async Task APaymentThatBelongsToNoOLandOrderIsIgnored()
    {
        var (f, order) = await PaidOrder();
        Assert.Null(await f.Service.PaymentReversed("pi_other", "refunded", default));
        Assert.Equal("paid", order.State);
    }

    [Fact]
    public async Task ASignedChargeRefundedEventChangesTheOrderState()
    {
        var (f, order) = await PaidOrder();
        var controller = new OLandController();
        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string body = System.Text.Json.JsonSerializer.Serialize(new
        {
            id = "evt_refund", @object = "event", type = "charge.refunded", created = timestamp, api_version = Stripe.StripeConfiguration.ApiVersion,
            request = new { id = "req_refund", idempotency_key = (string)null },
            data = new { @object = new { id = "ch_test_1", @object = "charge", refunded = true, payment_intent = "pi_test_1" } }
        });
        using var hmac = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(Secret));
        string signature = Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(timestamp + "." + body)));
        var context = new DefaultHttpContext();
        context.Request.Headers["Stripe-Signature"] = $"t={timestamp},v1={signature}";
        context.Request.Body = new System.IO.MemoryStream(Encoding.UTF8.GetBytes(body));
        controller.ControllerContext = new ControllerContext { HttpContext = context };

        var settings = new NextGenSoftware.OASIS.API.DNA.OLandCommerceSettings { StripeWebhookSecret = Secret };
        var response = await controller.OLandStripeWebhook(f.Service, settings);

        Assert.IsType<OkObjectResult>(response);
        Assert.Equal("refunded", order.State);
    }

    [Fact]
    public async Task APartiallyRefundedChargeDoesNotChangeTheOrder()
    {
        var (f, order) = await PaidOrder();
        var controller = new OLandController();
        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string body = System.Text.Json.JsonSerializer.Serialize(new
        {
            id = "evt_partial", @object = "event", type = "charge.refunded", created = timestamp, api_version = Stripe.StripeConfiguration.ApiVersion,
            request = new { id = "req_partial", idempotency_key = (string)null },
            data = new { @object = new { id = "ch_test_1", @object = "charge", refunded = false, payment_intent = "pi_test_1" } }
        });
        using var hmac = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(Secret));
        var context = new DefaultHttpContext();
        context.Request.Headers["Stripe-Signature"] = $"t={timestamp},v1={Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(timestamp + "." + body)))}";
        context.Request.Body = new System.IO.MemoryStream(Encoding.UTF8.GetBytes(body));
        controller.ControllerContext = new ControllerContext { HttpContext = context };
        await controller.OLandStripeWebhook(f.Service, new NextGenSoftware.OASIS.API.DNA.OLandCommerceSettings { StripeWebhookSecret = Secret });
        Assert.Equal("paid", order.State);
    }
}

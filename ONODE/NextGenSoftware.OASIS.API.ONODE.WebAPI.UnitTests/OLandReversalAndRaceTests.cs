using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The card checkout holds a buyer's parcels from the quote until the payment is granted. These tests cover the races and reversals
/// that can lose a paying buyer's parcels or mint for money that was returned.
/// </summary>
public sealed class OLandReversalAndRaceTests
{
    private const string Intent = "pi_test";

    private static async Task<(OLandCommerceContractTests.Fixture F, OLandOrder Order)> Quoted()
    {
        var f = new OLandCommerceContractTests.Fixture();
        f.Payments.Setup(p => p.OrderIdForPayment(Intent, It.IsAny<CancellationToken>())).ReturnsAsync((string?)null);
        var order = await f.Service.Quote(f.Actor, Guid.NewGuid().ToString("D"), f.Request(), default);
        f.Payments.Setup(p => p.OrderIdForPayment(Intent, It.IsAny<CancellationToken>())).ReturnsAsync(order.Id);
        return (f, order);
    }

    private static async Task<(OLandCommerceContractTests.Fixture F, OLandOrder Order)> Paid()
    {
        var (f, order) = await Quoted();
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync(("paid", "stripe:cs_test_order", f.Now));
        await f.Service.StripeNotification(order.Id, "cs_test_order", default);
        Assert.Equal("paid", order.State);
        return (f, order);
    }

    [Fact]
    public async Task AHoldReleasedWhileTheSessionIsBeingCreatedClosesTheSessionAndRefusesTheCheckout()
    {
        var (f, order) = await Quoted();
        // While Stripe creates the session the quote time passes and another read releases the hold.
        f.Payments.Setup(p => p.CreateStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).Returns(async () =>
        {
            f.Now = order.ExpiresUtc.AddSeconds(1);
            await f.Service.Status(f.Actor, order.Id, default);
            return ("cs_late", "https://checkout.stripe.com/late");
        });

        var refused = await Assert.ThrowsAsync<OLandCommerceException>(() => f.Service.BeginCheckout(f.Actor, order.Id, default));

        Assert.Equal("OLAND_ORDER_CLOSED", refused.Code);
        f.Payments.Verify(p => p.ExpireStripe("cs_late", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("expired", order.State);
        Assert.Null(order.StripeSessionId);
        Assert.Empty(f.Store.Held);
    }

    [Fact]
    public async Task ACheckoutStillStartingAfterItsQuoteTimeCannotBeRestarted()
    {
        var (f, order) = await Quoted();
        order.State = "checkout_starting";
        f.Now = order.ExpiresUtc.AddSeconds(1);

        var refused = await Assert.ThrowsAsync<OLandCommerceException>(() => f.Service.BeginCheckout(f.Actor, order.Id, default));

        Assert.Equal("OLAND_QUOTE_EXPIRED", refused.Code);
        f.Payments.Verify(p => p.CreateStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal("expired", order.State);
        Assert.Empty(f.Store.Held);
    }

    [Fact]
    public async Task AnOrderWithASessionIsNotReleasedByTheNoSessionRelease()
    {
        var (f, order) = await Quoted();
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Now = order.ExpiresUtc.AddMinutes(5);

        var status = await f.Service.Status(f.Actor, order.Id, default);

        Assert.Equal("checkout_starting", status.State);
        Assert.Single(f.Store.Held);
    }

    [Fact]
    public async Task AProviderThatIsDownKeepsTheHoldInsteadOfFailingTheRead()
    {
        var (f, order) = await Quoted();
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OLandCommerceException("OLAND_PAYMENT_UNAVAILABLE", "The card payment provider is not available. Try again shortly."));

        var status = await f.Service.Status(f.Actor, order.Id, default);

        Assert.Equal("checkout_starting", status.State);
        Assert.Single(f.Store.Held);
    }

    [Fact]
    public async Task ADisputeTheMerchantWinsMakesThePaidOrderMintableAgain()
    {
        var (f, order) = await Paid();

        await f.Service.PaymentReversed(Intent, "disputed", default);
        Assert.Equal("disputed", order.State);
        Assert.All(f.Store.Held.Values, p => Assert.True(p.Owned));
        await Assert.ThrowsAsync<OLandCommerceException>(() => f.Service.Fulfil(f.Actor, order.Id, default));

        await f.Service.PaymentReversed(Intent, "dispute_won", default);
        Assert.Equal("paid", order.State);
        await f.Service.Fulfil(f.Actor, order.Id, default);
        Assert.Equal("minted", order.MintState);
    }

    [Fact]
    public async Task AFullRefundOrALostDisputeReleasesTheParcels()
    {
        var (f, order) = await Paid();
        await f.Service.PaymentReversed(Intent, "disputed", default);
        Assert.NotEmpty(f.Store.Held);

        await f.Service.PaymentReversed(Intent, "refunded", default);

        Assert.Equal("refunded", order.State);
        Assert.Empty(f.Store.Held);
    }

    [Fact]
    public async Task ARefundBeforeTheGrantStopsALaterPaidReadGrantingTheOrder()
    {
        var (f, order) = await Quoted();
        await f.Service.BeginCheckout(f.Actor, order.Id, default);

        await f.Service.PaymentReversed(Intent, "refunded", default);
        Assert.Equal("refunded", order.State);
        Assert.Empty(f.Store.Held);

        // The late "completed" delivery now sees the session as paid.
        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync(("paid", "stripe:cs_test_order", f.Now));
        await Assert.ThrowsAsync<OLandCommerceException>(() => f.Service.StripeNotification(order.Id, "cs_test_order", default));
        Assert.Equal("refunded", order.State);
        await Assert.ThrowsAsync<OLandCommerceException>(() => f.Service.Fulfil(f.Actor, order.Id, default));
    }

    [Theory]
    [InlineData("refunded", "refunded", false)]
    [InlineData("disputed", "disputed", true)]
    public async Task APaymentTheProviderReportsAsReversedIsNotGranted(string status, string expectedState, bool keepsParcels)
    {
        var (f, order) = await Quoted();
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync((status, "stripe:cs_test_order", f.Now));

        await f.Service.StripeNotification(order.Id, "cs_test_order", default);

        Assert.Equal(expectedState, order.State);
        Assert.Equal(keepsParcels, f.Store.Held.Count > 0);
    }

    [Fact]
    public async Task ADisputeWonBeforeTheGrantWaitsForTheVerifiedPaymentToGrantIt()
    {
        var (f, order) = await Quoted();
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        await f.Service.PaymentReversed(Intent, "disputed", default);
        Assert.Equal("disputed", order.State);

        await f.Service.PaymentReversed(Intent, "dispute_won", default);
        Assert.Equal("checkout_starting", order.State);

        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync(("paid", "stripe:cs_test_order", f.Now));
        await f.Service.StripeNotification(order.Id, "cs_test_order", default);
        Assert.Equal("paid", order.State);
    }

    [Fact]
    public async Task AReversalDuringTheMintKeepsTheTransactionId()
    {
        var (f, order) = await Paid();
        f.Issuer.Setup(p => p.Mint(It.IsAny<OLandOrder>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(async () =>
        {
            await f.Service.PaymentReversed(Intent, "refunded", default);
            return ("minted", "mint-tx-1", "Minted");
        });

        await f.Service.Fulfil(f.Actor, order.Id, default);

        Assert.Equal("refunded", order.State);
        Assert.Equal("minted", order.MintState);
        Assert.Equal("mint-tx-1", order.MintTransactionId);
    }

    [Fact]
    public async Task MetadataIsServedForAMintedOrderAfterARefund()
    {
        var (f, order) = await Paid();
        await f.Service.Fulfil(f.Actor, order.Id, default);
        await f.Service.PaymentReversed(Intent, "refunded", default);

        var metadata = await f.Service.PublicNftMetadata(order.Id, default);

        Assert.NotNull(metadata);
    }
}

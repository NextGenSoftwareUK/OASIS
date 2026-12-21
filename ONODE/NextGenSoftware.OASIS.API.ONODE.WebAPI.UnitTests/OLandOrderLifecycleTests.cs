using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;
using Xunit;

/// <summary>Every unpaid OLAND state has a deadline, and a minted order keeps its transaction id however the caller behaves.</summary>
public sealed class OLandOrderLifecycleTests
{
    private static async Task<OLandOrder> Quoted(OLandCommerceContractTests.Fixture f, Guid? actor = null) =>
        await f.Service.Quote(actor ?? f.Actor, Guid.NewGuid().ToString("D"), f.Request(), default);

    [Fact]
    public async Task ACardCheckoutThatNeverGotASessionReleasesItsParcelsOnceTheQuoteExpires()
    {
        var f = new OLandCommerceContractTests.Fixture();
        f.Payments.Setup(p => p.CreateStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ThrowsAsync(new OLandCommerceException("OLAND_PAYMENT_UNVERIFIED", "Stripe unavailable"));
        var order = await Quoted(f);
        await Assert.ThrowsAsync<OLandCommerceException>(() => f.Service.BeginCheckout(f.Actor, order.Id, default));
        Assert.Equal("checkout_starting", order.State); Assert.Null(order.StripeSessionId);

        f.Now = order.ExpiresUtc.AddSeconds(1);
        var other = Guid.NewGuid();
        var second = await Quoted(f, other);            // the same parcel, a different buyer
        Assert.Equal("expired", order.State);
        Assert.Null(order.ActiveAvatar);
        Assert.NotNull(second.Id);
        Assert.NotNull(await Quoted(f));                // and the first buyer can quote again
    }

    [Fact]
    public async Task ANativePaymentThatIsNeverConfirmedReleasesItsParcelsAfterTheVerificationWindow()
    {
        var f = new OLandCommerceContractTests.Fixture();
        var order = await Quoted(f);
        order.PaymentMethod = "blockchain"; order.State = "payment_pending";

        f.Now = order.ExpiresUtc.AddMinutes(1);          // inside the window a late-confirmed payment can still arrive
        await Assert.ThrowsAsync<OLandCommerceException>(() => Quoted(f, Guid.NewGuid()));
        Assert.Equal("payment_pending", order.State);

        f.Now = order.ExpiresUtc + OLandCommerceService.NativeVerificationGrace + TimeSpan.FromSeconds(1);
        Assert.NotNull((await Quoted(f, Guid.NewGuid())).Id);
        Assert.Equal("expired", order.State);
        Assert.Null(order.ActiveAvatar);
    }

    [Fact]
    public async Task ACardCheckoutWithASessionIsGrantedNotReleasedWhenStripeSaysItWasPaid()
    {
        var f = new OLandCommerceContractTests.Fixture();
        var order = await Quoted(f);
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Now = order.ExpiresUtc.AddHours(1);
        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync(("paid", "stripe:cs_test_order", f.Now));
        await Assert.ThrowsAsync<OLandCommerceException>(() => Quoted(f, Guid.NewGuid()));
        Assert.Equal("paid", order.State);
    }

    [Fact]
    public async Task ACardCheckoutStripeStillHoldsOpenKeepsItsParcels()
    {
        var f = new OLandCommerceContractTests.Fixture();
        var order = await Quoted(f);
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Now = order.ExpiresUtc.AddHours(1);            // Stripe still reports the session as pending
        await Assert.ThrowsAsync<OLandCommerceException>(() => Quoted(f, Guid.NewGuid()));
        Assert.Equal("checkout_starting", order.State);
    }

    [Fact]
    public async Task TheParcelGridShowsParcelsOfADeadPaymentAsAvailable()
    {
        var f = new OLandCommerceContractTests.Fixture();
        var order = await Quoted(f);
        order.PaymentMethod = "blockchain"; order.State = "payment_pending";
        f.Now = order.ExpiresUtc + OLandCommerceService.NativeVerificationGrace + TimeSpan.FromSeconds(1);
        await f.Service.Grid(21.1619, -86.8515, 4, default);
        Assert.Equal("expired", order.State);
        Assert.Empty(f.Store.Held);
    }

    [Fact]
    public async Task TheMintResultIsRecordedEvenWhenTheCallerDisconnectsAfterTheMint()
    {
        var f = new OLandCommerceContractTests.Fixture();
        var order = await Quoted(f);
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync(("paid", "stripe:cs_test_order", f.Now));
        await f.Service.Status(f.Actor, order.Id, default);
        using var disconnect = new CancellationTokenSource();
        f.Issuer.Setup(p => p.Mint(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).Returns(() =>
        { disconnect.Cancel(); return Task.FromResult(("native-mint-test", "Minted")); });

        await f.Service.Fulfil(f.Actor, order.Id, disconnect.Token);

        Assert.Equal("minted", order.MintState);
        Assert.Equal("native-mint-test", order.MintTransactionId);
    }
}

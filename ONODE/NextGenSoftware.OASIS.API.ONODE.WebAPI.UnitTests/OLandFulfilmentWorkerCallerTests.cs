using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;
using Xunit;

// The fulfilment worker runs with no request. A minter-signed NFT mint resolves the buyer's own keys only for the
// caller, so the worker must name the buyer it delivers for; otherwise every paid order it picks up is refused.
public sealed class OLandFulfilmentWorkerCallerTests
{
    [Fact]
    public async Task TheWorkerDeliversAPaidOrderActingForItsBuyerOnly()
    {
        var f = new OLandCommerceContractTests.Fixture();
        var order = await f.Service.Quote(f.Actor, Guid.NewGuid().ToString("D"), f.Request(), default);
        await f.Service.BeginCheckout(f.Actor, order.Id, default);
        f.Payments.Setup(p => p.VerifyStripe(It.IsAny<OLandOrder>(), It.IsAny<CancellationToken>())).ReturnsAsync(("paid", "stripe:cs_test_order", f.Now));
        await f.Service.Status(f.Actor, order.Id, default);
        Assert.Equal("paid", order.State);

        var minted = new TaskCompletionSource<(Guid? Caller, bool BuyerMaySign, bool OtherMaySign)>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Issuer.Setup(p => p.Mint(It.IsAny<OLandOrder>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns((OLandOrder o, string _, CancellationToken _) =>
        {
            minted.TrySetResult((OASISRequestContext.CurrentAvatarId, MaySign(f.Actor), MaySign(Guid.NewGuid())));
            return Task.FromResult(("minted", "native-mint-test", "Minted test fixture"));
        });

        // A hosted service has no request context.
        OASISRequestContext.CurrentAvatar = null;
        OASISRequestContext.CurrentAvatarId = null;
        f.Settings.FulfilmentPollSeconds = 1;
        using var services = new ServiceCollection()
            .AddSingleton(f.Settings)
            .AddSingleton<IOLandOrderStore>(f.Store)
            .AddSingleton(f.Service)
            .BuildServiceProvider();
        var worker = new OLandFulfilmentWorker(services, NullLogger<OLandFulfilmentWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        try
        {
            var seen = await minted.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(f.Actor, seen.Caller);
            Assert.True(seen.BuyerMaySign, "the delivery may use the buyer's own keys");
            Assert.False(seen.OtherMaySign, "and nobody else's");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
        Assert.Equal("minted", order.MintState);
        Assert.Null(OASISRequestContext.CurrentAvatarId);
    }

    // Whether the caller check that guards an avatar's own keys passes for this avatar in the current flow. A check that
    // cannot be evaluated counts as refused.
    private static bool MaySign(Guid avatarId)
    {
        try { return !WalletManager.RequireCallerAvatar(avatarId).IsError; }
        catch (Exception) { return false; }
    }
}

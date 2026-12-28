using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Edge.Runtime;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.Edge.NearbySync.IntegrationTests;

/// <summary>Sync through a nearby gateway: TCP to the gateway, HTTP to the host. Signed: Tess (Claude).</summary>
public sealed class NearbyGatewayTests
{
    private static SyncExchangeRequest Request(Guid avatarId) => new SyncExchangeRequest
    { DeviceId = Guid.NewGuid(), AvatarId = avatarId, MaximumRemoteChanges = 10 };

    private static HyperDriveOfflineSessionGrant Grant(Guid avatarId) => new HyperDriveOfflineSessionGrant
    {
        GrantId = "g", AvatarId = avatarId, DeviceId = Guid.NewGuid(), IssuedUtc = DateTime.UtcNow,
        ExpiresUtc = DateTime.UtcNow.AddMinutes(10), Scopes = new[] { "hyperdrive.sync" }, Signature = "c2ln"
    };

    [Fact]
    public async Task TheGatewayForwardsAnExchangeCarryingAGrantToTheHost()
    {
        using var server = new LoopbackHostedSyncServer();
        var request = Request(server.AvatarId);
        request.OfflineSessionGrant = Grant(server.AvatarId);

        var result = await Gateway(server.BaseAddress).HandleAsync(request, CancellationToken.None);

        Assert.False(result.IsError, result.Message);
    }

    [Fact]
    public async Task TheDeviceDoesNotSendItsGrantToTheGateway()
    {
        using var server = new LoopbackHostedSyncServer();
        using var rig = await GatewayRig.StartAsync(server.BaseAddress, server.AvatarId);
        var request = Request(server.AvatarId);
        request.OfflineSessionGrant = Grant(server.AvatarId);

        var result = await rig.Transport.ExchangeAsync(request, CancellationToken.None);

        Assert.Equal("NEARBY_SESSION_FORWARDING_UNAVAILABLE", result.ErrorCode);
        Assert.Equal(0, server.Feed.ChangeCount);
    }

    private static GrantForwardingExchangeHandler Gateway(Uri host) =>
        new GrantForwardingExchangeHandler(new HttpClient { BaseAddress = host });

    [Fact]
    public async Task TheGatewayRefusesAMissingGrantAndAForeignAvatar()
    {
        using var server = new LoopbackHostedSyncServer();
        using var rig = await GatewayRig.StartAsync(server.BaseAddress, server.AvatarId);

        var ungranted = await rig.Transport.ExchangeAsync(Request(server.AvatarId), CancellationToken.None);
        var foreign = await rig.Transport.ExchangeAsync(Request(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal("NEARBY_GRANT_REQUIRED", ungranted.ErrorCode);
        Assert.Equal("NEARBY_AVATAR_MISMATCH", foreign.ErrorCode);
    }

    [Fact]
    public async Task AGatewayWithoutInternetSaysSo()
    {
        var avatar = Guid.NewGuid();
        var request = Request(avatar);
        request.OfflineSessionGrant = Grant(avatar);

        var result = await Gateway(LoopbackHostedSyncServer.DeadAddress()).HandleAsync(request, CancellationToken.None);

        Assert.Equal("NEARBY_UPSTREAM_UNAVAILABLE", result.ErrorCode);
    }

    [Fact]
    public async Task ARuntimeWithAnOfflineSessionCannotYetSyncThroughTheGateway()
    {
        using var server = new LoopbackHostedSyncServer();
        using var rig = await GatewayRig.StartAsync(server.BaseAddress, server.AvatarId);
        using var folder = new DeviceFolder();
        var hosted = server.CreateTransport();
        bool internet = true;
        var routed = new ConnectivityRoutedSyncTransport(hosted, rig.Transport, () => internet);
        await using var runtime = new OASISEdgeRuntime(folder.Options(server.AvatarId), routed, new ProcessSessionStore(),
            new EcdsaEdgeOfflineGrantValidator(Convert.ToBase64String(server.HostPublicKey)), offlineGrantTransport: hosted);
        var issued = await runtime.AcquireOfflineSessionAsync(new[] { "hyperdrive.sync" }, 30);
        Assert.False(issued.IsError, issued.Message);
        internet = false;
        Assert.False((await runtime.ResumeOfflineSessionAsync(new[] { "hyperdrive.sync" })).IsError);
        await runtime.Entities.SaveAsync(EdgeTestData.Note(Guid.NewGuid(), "{}"));

        var synced = await runtime.SetConnectivityAsync(true);

        // Nothing carrying the session leaves the device, so the gateway has nothing to forward with.
        Assert.True(synced.IsError);
        Assert.Equal(0, server.Feed.ChangeCount);
    }
}

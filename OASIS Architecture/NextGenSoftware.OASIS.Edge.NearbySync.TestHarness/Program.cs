using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Edge.NearbySync;
using OASIS.TestSupport;

// A device does not send its offline session through a nearby gateway. Signed: Tess (Claude).
using var server = new LoopbackHostedSyncServer();
using var rig = await GatewayRig.StartAsync(server.BaseAddress, server.AvatarId);
var grant = await server.CreateTransport().IssueOfflineSessionGrantAsync(new IssueHyperDriveOfflineSessionGrantRequest
{
    DeviceId = Guid.NewGuid(), RequestedScopes = new[] { "hyperdrive.sync" }, RequestedLifetimeMinutes = 10
}, CancellationToken.None);
var request = new SyncExchangeRequest
{
    DeviceId = grant.Result.DeviceId, AvatarId = server.AvatarId, MaximumRemoteChanges = 10
};
request.OfflineSessionGrant = grant.Result;
var result = await rig.Transport.ExchangeAsync(request, CancellationToken.None);
var refused = result.ErrorCode == "NEARBY_SESSION_FORWARDING_UNAVAILABLE";
Console.WriteLine($"{(refused ? "PASS" : "FAIL")} the device keeps its offline session to itself: {result.Message}");
return refused ? 0 : 1;

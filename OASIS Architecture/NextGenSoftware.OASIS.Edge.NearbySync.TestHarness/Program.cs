using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Edge.NearbySync;
using OASIS.TestSupport;

// An offline device reaches the host through a nearby gateway. Signed: Tess (Claude).
using var server = new LoopbackHostedSyncServer();
using var rig = await GatewayRig.StartAsync(server.BaseAddress, server.AvatarId);
var grant = await server.CreateTransport().IssueOfflineSessionGrantAsync(new IssueHyperDriveOfflineSessionGrantRequest
{
    DeviceId = Guid.NewGuid(), RequestedScopes = new[] { "hyperdrive.sync" }, RequestedLifetimeMinutes = 10
}, CancellationToken.None);
var result = await new GrantAttachingTransport(rig.Transport, grant.Result).ExchangeAsync(new SyncExchangeRequest
{
    DeviceId = grant.Result.DeviceId, AvatarId = server.AvatarId, MaximumRemoteChanges = 10
}, CancellationToken.None);
Console.WriteLine($"{(result.IsError ? "FAIL" : "PASS")} exchange through the nearby gateway {result.Message}");
return result.IsError ? 1 : 0;

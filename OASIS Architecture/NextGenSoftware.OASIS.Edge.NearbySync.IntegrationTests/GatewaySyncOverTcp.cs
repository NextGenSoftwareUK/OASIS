#nullable enable
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.Runtime;
using NextGenSoftware.OASIS.HyperDrive.Synchronization;

namespace NextGenSoftware.OASIS.Edge.NearbySync.IntegrationTests;

/// <summary>
/// An Edge runtime with a real SQLite outbox synchronizing through a paired nearby gateway over a real TCP socket:
/// the queued operation reaches the gateway once and a second cycle has nothing left to send.
/// </summary>
public static class GatewaySyncOverTcp
{
    private sealed class AcceptingGateway : INearbyExchangeHandler
    {
        public readonly List<Guid> Received = new();

        public Task<OASISResult<SyncExchangeResponse>> HandleAsync(SyncExchangeRequest request, CancellationToken cancellationToken)
        {
            Received.AddRange(request.Operations.Select(o => o.OperationId));
            return Task.FromResult(new OASISResult<SyncExchangeResponse>(new SyncExchangeResponse
            {
                OperationResults = request.Operations.Select(o => new SyncOperationResult
                {
                    OperationId = o.OperationId, Disposition = SyncOperationDisposition.Accepted, ResultVersionId = o.VersionId
                }).ToArray(),
                NextPullCheckpoint = "gateway-1"
            }));
        }
    }

    public sealed record Outcome(Guid Queued, Guid[] GatewayReceived, int Accepted, int SentOnSecondCycle);

    public static async Task<Outcome> RunAsync()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-edge-nearby-it-");
        try
        {
            var avatar = Guid.NewGuid();
            using var gatewayLink = new TcpNearbyLink(NearbyLinkKind.Lan, 1400, listenAddress: System.Net.IPAddress.Loopback);
            using var deviceLink = new TcpNearbyLink(NearbyLinkKind.Lan, 1400, listenAddress: System.Net.IPAddress.Loopback);
            gatewayLink.Start();
            deviceLink.Start();
            await deviceLink.ConnectAsync("127.0.0.1", gatewayLink.Port, CancellationToken.None);
            using var deviceIdentity = new NearbyIdentity();
            using var gatewayIdentity = new NearbyIdentity();
            deviceIdentity.TrustPeer(gatewayIdentity.PublicKey, Guid.NewGuid());
            gatewayIdentity.TrustPeer(deviceIdentity.PublicKey, avatar);
            using var device = new NearbyNode(deviceIdentity, new[] { deviceLink });
            using var gateway = new NearbyNode(gatewayIdentity, new[] { gatewayLink });
            var handler = new AcceptingGateway();
            _ = new NearbyPeerResponder(gateway, handler);

            using var runtime = new OASISEdgeRuntime(new EdgeRuntimeOptions
            {
                AvatarId = avatar, DeviceId = Guid.NewGuid(), DatabasePath = Path.Combine(directory.FullName, "edge.db")
            }, new NearbyPeerSyncTransport(device, gatewayIdentity.NodeId, TimeSpan.FromSeconds(10)));
            var operation = Guid.NewGuid();
            var queued = await runtime.Entities.QueueCommandAsync(new EdgeCommandRequest<HyperDriveMessageCommand>
            {
                OperationId = operation, EntityId = Guid.NewGuid(), EntityType = HyperDriveEntityTypes.MessageCommand,
                VersionId = Guid.NewGuid(), CreatedUtc = DateTime.UtcNow,
                Payload = new HyperDriveMessageCommand
                {
                    Action = HyperDriveMessageAction.Send, ToAvatarId = Guid.NewGuid(), Content = "via gateway", ClientTimestamp = DateTime.UtcNow
                }
            }, CancellationToken.None);
            if (queued.IsError) throw new InvalidOperationException(queued.Message);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            // Going online runs the first cycle.
            var first = await runtime.SetConnectivityAsync(true, timeout.Token);
            if (first.IsError) throw new InvalidOperationException(first.Message);
            var second = await runtime.SynchronizeAsync(timeout.Token);
            if (second.IsError) throw new InvalidOperationException(second.Message);
            return new Outcome(operation, handler.Received.ToArray(), first.Result.AcceptedOperationCount, second.Result.SentOperationCount);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            directory.Delete(true);
        }
    }
}

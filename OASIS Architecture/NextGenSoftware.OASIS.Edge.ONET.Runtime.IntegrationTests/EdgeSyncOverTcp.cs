#nullable enable
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.Runtime;
using NextGenSoftware.OASIS.ONET;

namespace NextGenSoftware.OASIS.Edge.ONET.Runtime.IntegrationTests;

/// <summary>
/// The shipping Edge ONET runtime synchronizing with a host node over real ONET TCP: signed capability discovery, then one
/// HyperDrive exchange. Peer binding (a hosted HTTP step in production) is accepted by a recording implementation here.
/// </summary>
public static class EdgeSyncOverTcp
{
    public static async Task<(OASISResult<SyncCycleResult> Started, int Exchanges, int Bindings)> RunAsync()
    {
        using var edgeKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var hostKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var (edge, edgeId, edgePublic) = await StartAsync(edgeKey);
        var (host, hostId, hostPublic) = await StartAsync(hostKey);
        var directory = Directory.CreateTempSubdirectory("oasis-edge-onet-it-");
        try
        {
            edge.RegisterNodePublicKey(hostId, hostPublic);
            host.RegisterNodePublicKey(edgeId, edgePublic);
            Check(await edge.ConnectToNodeAsync(hostId, $"127.0.0.1:{host.ListenPort}"));
            Check(await host.ConnectToNodeAsync(edgeId, $"127.0.0.1:{edge.ListenPort}"));

            using var hostEndpoint = new ONETRequestResponseEndpoint(new ONETTcpApplicationMessageChannel(host));
            var registry = new ONETCapabilityRegistry(hostEndpoint);
            var advertisement = await ONETCapabilityProof.CreateAsync(hostId, hostPublic, ONETNodeProfile.Full,
                new[] { "hyperdrive-sync-v3" }, Array.Empty<ONETProviderCapability>(), DateTime.UtcNow, TimeSpan.FromMinutes(10),
                (message, _) => Task.FromResult(new OASISResult<string>(Convert.ToBase64String(
                    hostKey.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256)))), default);
            Check(registry.RegisterLocal(advertisement.Result, hostId));
            var exchanges = 0;
            var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            hostEndpoint.RegisterHandler(ONETHyperDriveSyncTransport.OperationName, (_, _) =>
            {
                Interlocked.Increment(ref exchanges);
                return Task.FromResult(new OASISResult<string>
                {
                    Result = JsonSerializer.Serialize(new SyncExchangeResponse { NextPullCheckpoint = "checkpoint-1" }, web)
                });
            });

            var binder = new RecordingPeerBinder();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var runtime = new OASISEdgeOnetRuntime(new EdgeRuntimeOptions
            {
                AvatarId = Guid.NewGuid(), DeviceId = Guid.NewGuid(), DatabasePath = Path.Combine(directory.FullName, "edge.db")
            }, new ONETTcpApplicationMessageChannel(edge), hostId, binder);
            var started = await runtime.StartAsync(new TestIdentity(edgeId, edgePublic, edgeKey), new OnlineMonitor(), timeout.Token);
            return (started, exchanges, binder.CallCount);
        }
        finally
        {
            await edge.StopNetworkAsync();
            await host.StopNetworkAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            directory.Delete(true);
        }
    }

    private static async Task<(ONETProtocol Node, string Id, string PublicKey)> StartAsync(ECDsa key)
    {
        var publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var id = Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(publicKey))).ToLowerInvariant();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var node = new ONETProtocol(storageProvider: null) { ListenPort = port };
        Check(await node.StartNetworkAsync());
        node.RegisterLocalNodeIdentity(id, publicKey, Convert.ToBase64String(key.ExportPkcs8PrivateKey()));
        return (node, id, publicKey);
    }

    private static void Check<T>(OASISResult<T> result)
    {
        if (result.IsError) throw new InvalidOperationException(result.Message);
    }

    private sealed class RecordingPeerBinder : IHyperDrivePeerBindingTransport
    {
        public int CallCount { get; private set; }
        public Task<OASISResult<bool>> BindPeerAsync(BindHyperDrivePeerRequest request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(new OASISResult<bool>(true));
        }
    }
    private sealed class TestIdentity : IEdgeNodeIdentity
    {
        private readonly ECDsa? _key;
        public TestIdentity(string nodeId, string publicKey, ECDsa? key) { NodeId = nodeId; PublicKey = publicKey; _key = key; }
        public string NodeId { get; }
        public string PublicKey { get; }
        public Task<OASISResult<string>> SignAsync(string message, CancellationToken cancellationToken) =>
            Task.FromResult(_key == null
                ? new OASISResult<string> { IsError = true, ErrorCount = 1, ErrorCode = "NO_KEY" }
                : new OASISResult<string>(Convert.ToBase64String(
                    _key.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256))));
    }
    private sealed class OnlineMonitor : IEdgeConnectivityMonitor
    {
        public bool IsOnline => true;
        public event EventHandler<EdgeConnectivityChangedEventArgs>? ConnectivityChanged;
    }
}

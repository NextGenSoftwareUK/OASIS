using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.Runtime;
using NextGenSoftware.OASIS.ONET;

namespace NextGenSoftware.OASIS.Edge.ONET.Runtime.TestHarness;

/// <summary>
/// The Edge ONET runtime starts on a real ONET node: it binds its identity over HTTP, advertises itself to the hosted node's
/// capability registry and synchronizes with the real hosted processor on MongoDB over the signed, encrypted TCP channel.
/// </summary>
public static class EdgeOnetRuntimeRoundTrip
{
    private sealed record Identity(string Id, string Public, string Private);

    public static async Task<string> RunAsync()
    {
        var mongo = Environment.GetEnvironmentVariable("OASIS_SYNC_TEST_MONGODB_URI")
            ?? throw new InvalidOperationException("Set OASIS_SYNC_TEST_MONGODB_URI to a disposable MongoDB replica set.");
        var directory = Directory.CreateTempSubdirectory("oasis-onet-it-");
        var database = "oasis_onet_it_" + Guid.NewGuid().ToString("N");
        var provider = new MongoDBOASIS(mongo, database);
        var edge = new ONETProtocol(storageProvider: null) { ListenPort = FreePort() };
        var host = new ONETProtocol(storageProvider: null) { ListenPort = FreePort() };
        try
        {
            var activated = await provider.ActivateProviderAsync();
            Require(!activated.IsError, "MongoDB activation failed: " + activated.Message);
            Require(!(await edge.StartNetworkAsync()).IsError, "The edge ONET node did not start.");
            Require(!(await host.StartNetworkAsync()).IsError, "The hosted ONET node did not start.");

            Identity edgeId = NewIdentity(), hostId = NewIdentity();
            edge.RegisterLocalNodeIdentity(edgeId.Id, edgeId.Public, edgeId.Private);
            host.RegisterLocalNodeIdentity(hostId.Id, hostId.Public, hostId.Private);
            edge.RegisterNodePublicKey(hostId.Id, hostId.Public);
            host.RegisterNodePublicKey(edgeId.Id, edgeId.Public);
            Require(!(await edge.ConnectToNodeAsync(hostId.Id, $"127.0.0.1:{host.ListenPort}")).IsError, "Edge could not connect.");
            Require(!(await host.ConnectToNodeAsync(edgeId.Id, $"127.0.0.1:{edge.ListenPort}")).IsError, "Host could not connect.");

            using var hostEndpoint = new ONETRequestResponseEndpoint(new ONETTcpApplicationMessageChannel(host));

            Guid avatarId = Guid.NewGuid(), deviceId = Guid.NewGuid();
            var processor = new HostedHyperDriveSyncProcessor(provider);
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            hostEndpoint.RegisterHandler(ONETHyperDriveSyncTransport.OperationName, async (context, cancellationToken) =>
            {
                var request = JsonSerializer.Deserialize<SyncExchangeRequest>(context.PayloadJson, json);
                var exchanged = await processor.ExchangeAsync(avatarId, request, cancellationToken);
                return new OASISResult<string>
                {
                    IsError = exchanged.IsError, ErrorCode = exchanged.ErrorCode, Message = exchanged.Message,
                    Result = exchanged.IsError ? null : JsonSerializer.Serialize(exchanged.Result, json)
                };
            });

            var registry = new ONETCapabilityRegistry(hostEndpoint);

            // The authenticated HTTPS bootstrap route that records the device's ONET identity.
            var port = FreePort();
            using var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();
            var bound = Task.Run(async () =>
            {
                var context = await listener.GetContextAsync();
                var body = Encoding.UTF8.GetBytes(HyperDriveJson.Serialize(new OASISResult<bool>(true)));
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
                return context.Request.Url.AbsolutePath;
            });
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };

            await using (var runtime = new OASISEdgeOnetRuntime(new EdgeRuntimeOptions
            {
                AvatarId = avatarId, DeviceId = deviceId, DatabasePath = Path.Combine(directory.FullName, "edge.sqlite")
            }, new ONETTcpApplicationMessageChannel(edge), hostId.Id, new HttpHyperDriveSyncTransport(http)))
            {
                using var monitor = new DesktopEdgeConnectivityMonitor();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var started = await runtime.StartAsync(new NodeIdentity(edgeId), monitor, timeout.Token);
                Require(!started.IsError, "The Edge ONET runtime did not start: " + started.Message);
                Require((await bound.WaitAsync(timeout.Token)).EndsWith("onet-peer-binding"), "The identity was not bound.");
                Require(registry.TryGetCurrent(edgeId.Id, out _), "The hosted registry did not receive the advertisement.");
                Require(runtime.EdgeRuntime.Status.Synchronization == EdgeSynchronizationState.Synchronized,
                    "The runtime did not synchronize: " + runtime.EdgeRuntime.Status.Synchronization);
            }
            return "Edge ONET runtime bound, advertised and synchronized with the hosted node over ONET.";
        }
        finally
        {
            await edge.StopNetworkAsync();
            await host.StopNetworkAsync();
            await provider.DeActivateProviderAsync();
            await new MongoDB.Driver.MongoClient(mongo).DropDatabaseAsync(database);
            directory.Delete(recursive: true);
        }
    }

    private sealed class NodeIdentity(Identity identity) : IEdgeNodeIdentity
    {
        public string NodeId => identity.Id;
        public string PublicKey => identity.Public;

        public Task<OASISResult<string>> SignAsync(string message, CancellationToken cancellationToken)
        {
            using var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(Convert.FromBase64String(identity.Private), out _);
            return Task.FromResult(new OASISResult<string>(Convert.ToBase64String(
                key.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256))));
        }
    }

    private static Identity NewIdentity()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var spki = key.ExportSubjectPublicKeyInfo();
        return new Identity(Convert.ToHexString(SHA256.HashData(spki)).ToLowerInvariant(),
            Convert.ToBase64String(spki), Convert.ToBase64String(key.ExportPkcs8PrivateKey()));
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

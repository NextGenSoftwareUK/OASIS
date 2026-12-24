using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.ONET.TestHarness;

/// <summary>
/// A real Edge SQLite device synchronizes with the real hosted processor on MongoDB over ONET: two ONET nodes with their own
/// identities, the signed and encrypted TCP channel between them, and the ONET sync transport.
/// </summary>
public static class OnetSyncRoundTrip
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

            using var edgeEndpoint = new ONETRequestResponseEndpoint(new ONETTcpApplicationMessageChannel(edge));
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

            using var store = new EdgeSQLiteSyncStateStore(Path.Combine(directory.FullName, "edge.sqlite"));
            var saved = await store.ApplyLocalMutationAsync(new EdgeLocalMutation
            {
                OperationId = Guid.NewGuid(), DeviceId = deviceId, AvatarId = avatarId, EntityId = Guid.NewGuid(),
                EntityType = "oasis.tests.note.v1", Kind = SyncOperationKind.Upsert, BaseVersionId = Guid.Empty,
                LocalVersionId = Guid.NewGuid(), PayloadJson = "{\"text\":\"over ONET\"}", CreatedUtc = DateTime.UtcNow
            }, default);
            Require(!saved.IsError, "Local write failed: " + saved.Message);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var transport = new ONETHyperDriveSyncTransport(edgeEndpoint, hostId.Id);
            var synced = await new HyperDriveSyncCoordinator(deviceId, avatarId, store, transport)
                .SynchronizeOnceAsync(cancellationToken: timeout.Token);
            Require(!synced.IsError, "Synchronization over ONET failed: " + synced.Message);
            Require(synced.Result.AcceptedOperationCount == 1, "The hosted node did not accept the edit.");
            Require((await store.GetPendingOperationCountAsync(default)).Result == 0, "The accepted edit stayed in the outbox.");
            return "Edge edit accepted by the hosted node over the signed, encrypted ONET TCP channel.";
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

using System.Net;
using System.Net.Sockets;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

namespace NextGenSoftware.OASIS.HyperDrive.Synchronization.TestHarness;

/// <summary>
/// Two real Edge SQLite devices of one avatar synchronize over HTTP with the real hosted processor on MongoDB: an edit made
/// offline survives a failed exchange, is accepted once the node is reachable, and arrives on the second device.
/// </summary>
public static class SyncRoundTrip
{
    public static async Task<string> RunAsync()
    {
        var mongo = Environment.GetEnvironmentVariable("OASIS_SYNC_TEST_MONGODB_URI")
            ?? throw new InvalidOperationException("Set OASIS_SYNC_TEST_MONGODB_URI to a disposable MongoDB replica set.");
        var directory = Directory.CreateTempSubdirectory("oasis-sync-it-");
        var database = "oasis_sync_it_" + Guid.NewGuid().ToString("N");
        var provider = new MongoDBOASIS(mongo, database);
        try
        {
            var activated = await provider.ActivateProviderAsync();
            Require(!activated.IsError, "MongoDB activation failed: " + activated.Message);

            Guid avatarId = Guid.NewGuid(), firstDevice = Guid.NewGuid(), secondDevice = Guid.NewGuid();
            Guid entityId = Guid.NewGuid(), versionId = Guid.NewGuid();
            const string type = "oasis.tests.note.v1", payload = "{\"text\":\"written offline\"}";
            var port = FreePort();
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            var transport = new HttpHyperDriveSyncTransport(http);
            using var first = new EdgeSQLiteSyncStateStore(Path.Combine(directory.FullName, "first.sqlite"));
            using var second = new EdgeSQLiteSyncStateStore(Path.Combine(directory.FullName, "second.sqlite"));

            var saved = await first.ApplyLocalMutationAsync(new EdgeLocalMutation
            {
                OperationId = Guid.NewGuid(), DeviceId = firstDevice, AvatarId = avatarId, EntityId = entityId,
                EntityType = type, Kind = SyncOperationKind.Upsert, BaseVersionId = Guid.Empty,
                LocalVersionId = versionId, PayloadJson = payload, CreatedUtc = DateTime.UtcNow
            }, default);
            Require(!saved.IsError, "Local write failed: " + saved.Message);

            var firstSync = new HyperDriveSyncCoordinator(firstDevice, avatarId, first, transport);
            var offline = await firstSync.SynchronizeOnceAsync();
            Require(offline.IsError, "Synchronizing with no node listening reported success.");
            Require((await first.GetPendingOperationCountAsync(default)).Result == 1, "The offline edit left the outbox.");

            using var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();
            var serving = ServeAsync(listener, new HostedHyperDriveSyncProcessor(provider), avatarId);

            var pushed = await firstSync.SynchronizeOnceAsync();
            Require(!pushed.IsError, "Push failed: " + pushed.Message);
            Require(pushed.Result.AcceptedOperationCount == 1, "The node did not accept the edit.");
            Require((await first.GetPendingOperationCountAsync(default)).Result == 0, "The accepted edit stayed in the outbox.");

            var secondSync = new HyperDriveSyncCoordinator(secondDevice, avatarId, second, transport);
            for (var page = 0; page < 10; page++)
            {
                var pulled = await secondSync.SynchronizeOnceAsync();
                Require(!pulled.IsError, "Pull failed: " + pulled.Message);
                if (!pulled.Result.HasMoreRemoteChanges) break;
            }
            var entity = await second.LoadEntityAsync(type, entityId, default);
            Require(!entity.IsError && entity.Result != null, "The second device did not receive the edit: " + entity.Message);
            Require(entity.Result.PayloadJson == payload && entity.Result.VersionId == versionId, "The replicated edit differs.");

            listener.Stop();
            await serving;
            return "Offline edit kept, accepted by the hosted node and replicated to a second device.";
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            await new MongoDB.Driver.MongoClient(mongo).DropDatabaseAsync(database);
            directory.Delete(recursive: true);
        }
    }

    // The wire contract of HyperDriveSyncController, without its avatar authentication.
    private static async Task ServeAsync(HttpListener listener, HostedHyperDriveSyncProcessor processor, Guid avatarId)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception) when (!listener.IsListening) { return; }
            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            var request = HyperDriveJson.Deserialize<SyncExchangeRequest>(await reader.ReadToEndAsync());
            var result = await processor.ExchangeAsync(avatarId, request, default);
            var body = Encoding.UTF8.GetBytes(HyperDriveJson.Serialize(result));
            context.Response.StatusCode = result.IsError ? 400 : 200;
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(body);
            context.Response.Close();
        }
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

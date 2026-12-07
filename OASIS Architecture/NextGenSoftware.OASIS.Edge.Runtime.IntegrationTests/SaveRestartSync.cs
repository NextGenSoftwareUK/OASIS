#nullable enable
using System.Net;
using System.Net.Sockets;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.Runtime;
using NextGenSoftware.OASIS.HyperDrive.Synchronization;

namespace NextGenSoftware.OASIS.Edge.Runtime.IntegrationTests;

/// <summary>
/// The Edge runtime saves while offline, is disposed, restarts on the same database and delivers the operation over real
/// HTTP to a loopback server standing in for the hosted <c>api/hyperdrive/sync/exchange</c> route.
/// </summary>
public static class SaveRestartSync
{
    public sealed record Outcome(Guid Saved, Guid[] Delivered, string RequestPath, int Accepted, int PendingAfterSync);

    public static async Task<Outcome> RunAsync()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-edge-runtime-it-");
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var server = new HttpListener();
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        try
        {
            Guid avatar = Guid.NewGuid(), device = Guid.NewGuid();
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromSeconds(20) };
            var options = new EdgeRuntimeOptions
            {
                AvatarId = avatar, DeviceId = device, DatabasePath = Path.Combine(directory.FullName, "edge.db")
            };
            var transport = new HttpHyperDriveSyncTransport(client);
            var operation = Guid.NewGuid();
            var first = new OASISEdgeRuntime(options, transport);
            var saved = await first.SaveLocalAsync(new EdgeLocalMutation
            {
                OperationId = operation, DeviceId = device, AvatarId = avatar,
                EntityId = Guid.NewGuid(), EntityType = "holon", Kind = SyncOperationKind.Upsert, LocalVersionId = Guid.NewGuid(),
                PayloadJson = "{\"name\":\"offline\"}", CreatedUtc = DateTime.UtcNow
            });
            if (saved.IsError) throw new InvalidOperationException(saved.Message);
            await first.DisposeAsync();
            await using var second = new OASISEdgeRuntime(options, transport);

            var delivered = new List<Guid>();
            var path = "";
            var serving = Task.Run(async () =>
            {
                var context = await server.GetContextAsync();
                path = context.Request.Url!.AbsolutePath;
                using var reader = new StreamReader(context.Request.InputStream);
                var request = HyperDriveJson.Deserialize<SyncExchangeRequest>(await reader.ReadToEndAsync());
                delivered.AddRange(request.Operations.Select(o => o.OperationId));
                var body = Encoding.UTF8.GetBytes(HyperDriveJson.Serialize(new OASISResult<SyncExchangeResponse>(new SyncExchangeResponse
                {
                    OperationResults = request.Operations.Select(o => new SyncOperationResult
                    {
                        OperationId = o.OperationId, Disposition = SyncOperationDisposition.Accepted, ResultVersionId = o.VersionId
                    }).ToArray(),
                    NextPullCheckpoint = "host-1"
                })));
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
            });
            var synced = await second.SetConnectivityAsync(true);
            if (synced.IsError) throw new InvalidOperationException(synced.Message);
            await serving;
            var accepted = synced.Result.AcceptedOperationCount;
            var pending = await second.LocalStore.GetPendingOperationCountAsync(default);
            return new Outcome(operation, delivered.ToArray(), path, accepted, (int)pending.Result);
        }
        finally
        {
            server.Stop();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            directory.Delete(true);
        }
    }
}

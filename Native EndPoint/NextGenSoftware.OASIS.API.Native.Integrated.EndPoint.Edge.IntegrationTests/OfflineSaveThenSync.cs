#nullable enable
using System.Net;
using System.Net.Sockets;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Native.EndPoint.Edge;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.Runtime;
using NextGenSoftware.OASIS.HyperDrive.Synchronization;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge.IntegrationTests;

/// <summary>
/// The Edge native endpoint saves while offline, then goes online and delivers the operation over real HTTP to a loopback
/// server standing in for the hosted <c>api/hyperdrive/sync/exchange</c> route.
/// </summary>
public static class OfflineSaveThenSync
{
    public sealed record Outcome(Guid Saved, Guid[] Delivered, string RequestPath, int Accepted);

    public static async Task<Outcome> RunAsync()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-edge-endpoint-it-");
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
            await using var api = new OASISEdgeAPI(new EdgeRuntimeOptions
            {
                AvatarId = avatar, DeviceId = device, DatabasePath = Path.Combine(directory.FullName, "edge.db")
            }, client);
            var operation = Guid.NewGuid();
            var saved = await api.SaveAsync(new EdgeLocalMutation
            {
                OperationId = operation, DeviceId = device, AvatarId = avatar,
                EntityId = Guid.NewGuid(), EntityType = "holon", Kind = SyncOperationKind.Upsert, LocalVersionId = Guid.NewGuid(),
                PayloadJson = "{\"name\":\"offline\"}", CreatedUtc = DateTime.UtcNow
            });
            if (saved.IsError) throw new InvalidOperationException(saved.Message);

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
            var synced = await api.SetConnectivityAsync(true);
            if (synced.IsError) throw new InvalidOperationException(synced.Message);
            await serving;
            return new Outcome(operation, delivered.ToArray(), path, synced.Result.AcceptedOperationCount);
        }
        finally
        {
            server.Stop();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            directory.Delete(true);
        }
    }
}

#nullable enable
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.Runtime;

namespace NextGenSoftware.OASIS.Edge.Messaging.IntegrationTests;

/// <summary>
/// One send through the real Edge runtime outbox, one server sync over real HTTP from a loopback server standing in for
/// the hosted <c>api/messaging/sync</c> route, then a reopen of the message store from disk.
/// </summary>
public static class MessagingEndToEnd
{
    public sealed record Outcome(EdgeMessageState SentState, int NewFromServer, string RequestPath, string[] ReloadedContents);

    public static async Task<Outcome> RunAsync()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-edge-messaging-it-");
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var server = new HttpListener();
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        try
        {
            Guid me = Guid.NewGuid(), friend = Guid.NewGuid();
            var storePath = Path.Combine(directory.FullName, "messages.json");
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            using var runtime = new OASISEdgeRuntime(new EdgeRuntimeOptions
            {
                AvatarId = me, DeviceId = Guid.NewGuid(), DatabasePath = Path.Combine(directory.FullName, "edge.db")
            }, new HttpHyperDriveSyncTransport(client));
            using var service = new EdgeMessagingService(me, new EdgeMessageStore(storePath), new EdgeRuntimeMessageCommandQueue(runtime));

            var sent = await service.SendAsync(friend, "hello");
            if (sent.IsError) throw new InvalidOperationException(sent.Message);

            var path = "";
            var serving = Task.Run(async () =>
            {
                var context = await server.GetContextAsync();
                path = context.Request.Url!.AbsolutePath;
                var now = DateTime.UtcNow;
                var page = new OASISResult<EdgeServerSyncPage>
                {
                    Result = new EdgeServerSyncPage
                    {
                        NextCursor = now,
                        Messages = { new EdgeServerMessage { Id = Guid.NewGuid(), ConversationId = EdgeConversationId.Direct(me, friend),
                            FromAvatarId = friend, ToAvatarId = me, Content = "hi back", Timestamp = now, ReceivedAt = now, DeliveryState = 1 } }
                    }
                };
                var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(page, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
            });
            var synced = await service.SyncFromServerAsync(new HttpEdgeMessagingApi(client));
            if (synced.IsError) throw new InvalidOperationException(synced.Message);
            await serving;

            var reloaded = new EdgeMessageStore(storePath).GetConversation(EdgeConversationId.Direct(me, friend));
            return new Outcome(sent.Result.State, synced.Result, path, reloaded.Select(m => m.Content).OrderBy(c => c).ToArray());
        }
        finally
        {
            server.Stop();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            directory.Delete(true);
        }
    }
}

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.NearbySync;
using NextGenSoftware.OASIS.Edge.Runtime;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.Edge.Messaging.IntegrationTests;

/// <summary>Real file store, real runtime outbox, loopback HTTP and nearby TCP. Signed: Tess (Claude).</summary>
public sealed class MessagingDeliveryTests
{
    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    [Fact]
    public async Task ASentMessageIsStoredAndQueuedAcrossARestart()
    {
        using var server = new LoopbackHostedSyncServer();
        using var folder = new DeviceFolder();
        var options = folder.Options(server.AvatarId);
        var path = Path.ChangeExtension(options.DatabasePath, "messages.json");
        var other = Guid.NewGuid();
        await using var runtime = new OASISEdgeRuntime(options, server.CreateTransport());
        using var messaging = new EdgeMessagingService(server.AvatarId, new EdgeMessageStore(path),
            new EdgeRuntimeMessageCommandQueue(runtime));

        var sent = await messaging.SendAsync(other, "hello");

        Assert.False(sent.IsError, sent.Message);
        Assert.Equal(EdgeMessageState.Queued, sent.Result.State);
        Assert.Equal("hello", Assert.Single(new EdgeMessageStore(path).GetConversation(sent.Result.ConversationId)).Content);
        Assert.Equal(1, (await runtime.LocalStore.GetPendingOperationCountAsync(CancellationToken.None)).Result);
    }

    [Fact]
    public async Task ServerMessagesArePulledOnceAndAReceiptIsQueued()
    {
        using var syncServer = new LoopbackHostedSyncServer();
        using var folder = new DeviceFolder();
        var me = syncServer.AvatarId;
        var message = new EdgeServerMessage
        {
            Id = Guid.NewGuid(), FromAvatarId = Guid.NewGuid(), ToAvatarId = me, Content = "from server",
            Timestamp = DateTime.UtcNow, ReceivedAt = DateTime.UtcNow
        };
        var address = $"http://localhost:{FreePort()}/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(address);
        listener.Start();
        var serving = Task.Run(async () =>
        {
            for (int i = 0; i < 2; i++)
            {
                var context = await listener.GetContextAsync();
                var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new OASISResult<EdgeServerSyncPage>(
                    new EdgeServerSyncPage { Messages = { message }, NextCursor = message.Timestamp })));
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        });
        await using var runtime = new OASISEdgeRuntime(folder.Options(me), syncServer.CreateTransport());
        using var messaging = new EdgeMessagingService(me, new EdgeMessageStore(), new EdgeRuntimeMessageCommandQueue(runtime));
        var api = new HttpEdgeMessagingApi(new HttpClient { BaseAddress = new Uri(address) });

        var first = await messaging.SyncFromServerAsync(api);
        var second = await messaging.SyncFromServerAsync(api);
        await serving;

        Assert.Equal(1, first.Result);
        Assert.Equal(0, second.Result);
        Assert.Equal("from server", Assert.Single(messaging.GetMessages(message.FromAvatarId)).Content);
        Assert.Equal(1, (await runtime.LocalStore.GetPendingOperationCountAsync(CancellationToken.None)).Result);
    }

    [Fact]
    public async Task AnUnreachableServerIsReported()
    {
        using var folder = new DeviceFolder();
        var me = Guid.NewGuid();
        await using var runtime = new OASISEdgeRuntime(folder.Options(me),
            new NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization.HttpHyperDriveSyncTransport(
                new HttpClient { BaseAddress = LoopbackHostedSyncServer.DeadAddress() }));
        using var messaging = new EdgeMessagingService(me, new EdgeMessageStore(), new EdgeRuntimeMessageCommandQueue(runtime));

        var result = await messaging.SyncFromServerAsync(new HttpEdgeMessagingApi(
            new HttpClient { BaseAddress = LoopbackHostedSyncServer.DeadAddress() }));

        Assert.Equal("MESSAGING_UNREACHABLE", result.ErrorCode);
    }

    [Fact]
    public async Task APairedNearbyRecipientGetsTheMessageDirectly()
    {
        using var server = new LoopbackHostedSyncServer();
        using var folder = new DeviceFolder();
        var alice = server.AvatarId;
        var bob = Guid.NewGuid();
        using var aliceKey = new NearbyIdentity();
        using var bobKey = new NearbyIdentity();
        aliceKey.TrustPeer(bobKey.PublicKey, bob);
        bobKey.TrustPeer(aliceKey.PublicKey, alice);
        using var aliceLink = new TcpNearbyLink();
        using var bobLink = new TcpNearbyLink();
        using var aliceNode = new NearbyNode(aliceKey, new INearbyLink[] { aliceLink });
        using var bobNode = new NearbyNode(bobKey, new INearbyLink[] { bobLink });
        bobLink.Start();
        await aliceLink.ConnectAsync("127.0.0.1", bobLink.Port, CancellationToken.None);
        await EdgeTestData.WaitForAsync(() => bobLink.ConnectedPeerIds.Count > 0);
        await using var runtime = new OASISEdgeRuntime(folder.Options(alice), server.CreateTransport());
        using var sender = new EdgeMessagingService(alice, new EdgeMessageStore(),
            new EdgeRuntimeMessageCommandQueue(runtime), aliceNode, aliceKey);
        // Bob only receives here, so the queue is never used on that side.
        using var receiver = new EdgeMessagingService(bob, new EdgeMessageStore(),
            new EdgeRuntimeMessageCommandQueue(runtime), bobNode, bobKey);

        var sent = await sender.SendAsync(bob, "nearby");

        Assert.Equal(EdgeMessageState.Delivered, sent.Result.State);
        Assert.Equal("nearby", Assert.Single(receiver.GetMessages(alice)).Content);
    }
}

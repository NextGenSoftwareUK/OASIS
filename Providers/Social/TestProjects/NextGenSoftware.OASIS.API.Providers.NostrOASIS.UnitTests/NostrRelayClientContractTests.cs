using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NostrOASIS.UnitTests;

/// <summary>
/// The relay-client contract of the Nostr storage backend: a relay that accepts a connection and never answers is tried
/// again on a new connection, at most three attempts, each with a reply deadline. These tests run a real WebSocket relay
/// that goes silent on chosen connections; nothing in the backend is replaced.
/// </summary>
[TestClass]
public sealed class NostrRelayClientContractTests
{
    private const string Secret = "0101010101010101010101010101010101010101010101010101010101010101";
    private static readonly TimeSpan Deadline = TimeSpan.FromMilliseconds(400);

    [TestMethod]
    public async Task ARelayThatNeverAnswersTheFirstTwoConnectionsIsReachedOnTheThird()
    {
        await using var relay = new FaultyRelay(silentConnections: 2);
        var backend = new NostrRelayKeyValueBackend(new[] { relay.Url }, Secret, Deadline);

        Assert.IsNull(await backend.GetAsync("missing"));
        Assert.AreEqual(3, relay.Connections);
    }

    [TestMethod]
    public async Task ARelayThatNeverAnswersFailsAfterExactlyThreeAttempts()
    {
        await using var relay = new FaultyRelay(silentConnections: int.MaxValue);
        var backend = new NostrRelayKeyValueBackend(new[] { relay.Url }, Secret, Deadline);

        await Assert.ThrowsExceptionAsync<TimeoutException>(() => backend.GetAsync("missing"));
        Assert.AreEqual(3, relay.Connections);
    }

    [TestMethod]
    public async Task APublishToARelayThatGoesSilentIsRepeatedWithTheSameSignedEvent()
    {
        await using var relay = new FaultyRelay(silentConnections: 0, silentPublishes: 1);
        var backend = new NostrRelayKeyValueBackend(new[] { relay.Url }, Secret, Deadline);

        await backend.PutAsync("key", "value");

        Assert.AreEqual(2, relay.PublishedIds.Count);
        Assert.AreEqual(1, relay.PublishedIds.Distinct().Count());
    }

    [TestMethod]
    public async Task ARelayRefusalIsFinalAndNeverRepeated()
    {
        await using var relay = new FaultyRelay(silentConnections: 0, refuse: true);
        var backend = new NostrRelayKeyValueBackend(new[] { relay.Url }, Secret, Deadline);

        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => backend.PutAsync("key", "value"));
        Assert.AreEqual(1, relay.PublishedIds.Count);
    }

    [TestMethod]
    public async Task CancellationIsNeverRetried()
    {
        await using var relay = new FaultyRelay(silentConnections: int.MaxValue);
        var backend = new NostrRelayKeyValueBackend(new[] { relay.Url }, Secret, TimeSpan.FromSeconds(30));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => backend.GetAsync("missing", cancel.Token));
        Assert.AreEqual(1, relay.Connections);
    }

    private sealed class FaultyRelay : IAsyncDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private readonly int _silent;
        private readonly bool _refuse;
        private readonly int _silentPublishes;
        private int _connections;
        public readonly List<string> PublishedIds = new();

        public FaultyRelay(int silentConnections, bool refuse = false, int silentPublishes = 0)
        {
            _silent = silentConnections;
            _silentPublishes = silentPublishes;
            _refuse = refuse;
            var port = FreePort();
            Url = $"ws://127.0.0.1:{port}/";
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _loop = Task.Run(Accept);
        }

        public string Url { get; }
        public int Connections => Volatile.Read(ref _connections);

        private static int FreePort()
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private async Task Accept()
        {
            while (!_stop.IsCancellationRequested)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); } catch { return; }
                var number = Interlocked.Increment(ref _connections);
                _ = Task.Run(() => Serve(context, number));
            }
        }

        private async Task Serve(HttpListenerContext context, int number)
        {
            try
            {
                var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
                var buffer = new byte[64 * 1024];
                var received = await socket.ReceiveAsync(buffer, _stop.Token);
                if (number <= _silent)
                {
                    // Accept and read the request, then say nothing until the client gives up.
                    try { await socket.ReceiveAsync(buffer, _stop.Token); } catch { }
                    return;
                }
                using var frame = JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, received.Count));
                var root = frame.RootElement;
                string reply;
                if (root[0].GetString() == "REQ") reply = $"[\"EOSE\",\"{root[1].GetString()}\"]";
                else
                {
                    var id = root[1].GetProperty("id").GetString()!;
                    bool silent;
                    lock (PublishedIds) { PublishedIds.Add(id); silent = PublishedIds.Count <= _silentPublishes; }
                    if (silent)
                    {
                        // The event arrived and is recorded, but the relay never says OK.
                        try { await socket.ReceiveAsync(buffer, _stop.Token); } catch { }
                        return;
                    }
                    reply = _refuse ? $"[\"OK\",\"{id}\",false,\"blocked: test\"]" : $"[\"OK\",\"{id}\",true,\"\"]";
                }
                await socket.SendAsync(Encoding.UTF8.GetBytes(reply), WebSocketMessageType.Text, true, _stop.Token);
                try { await socket.ReceiveAsync(buffer, _stop.Token); } catch { }
            }
            catch { }
            finally { context.Response.Close(); }
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            _listener.Close();
            try { await _loop; } catch { }
        }
    }
}

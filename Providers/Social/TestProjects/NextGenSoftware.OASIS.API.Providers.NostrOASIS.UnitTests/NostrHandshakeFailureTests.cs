using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NostrOASIS.UnitTests;

[TestClass]
public sealed class NostrHandshakeFailureTests
{
    [TestMethod]
    public async Task BusyRelayConnectsWhenTheSecondHandshakeUpgrades()
    {
        await using var relay = new LoopbackRelay(HttpStatusCode.ServiceUnavailable, HttpStatusCode.SwitchingProtocols);
        using var invoker = new HttpMessageInvoker(new SocketsHttpHandler { UseProxy = false });
        using var socket = await NostrPublicRelayRead.ConnectWithBackoffAsync(invoker, relay.Uri, relay.Token);

        Assert.AreEqual(WebSocketState.Open, socket.State);
        Assert.AreEqual(2, relay.Attempts);
    }

    [TestMethod]
    public async Task PermanentlyBusyRelayStopsAfterThreeHandshakes()
    {
        await using var relay = new LoopbackRelay(HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable);
        using var invoker = new HttpMessageInvoker(new SocketsHttpHandler { UseProxy = false });

        var error = await Assert.ThrowsExceptionAsync<HttpRequestException>(() =>
            NostrPublicRelayRead.ConnectWithBackoffAsync(invoker, relay.Uri, relay.Token));

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, error.StatusCode);
        Assert.AreEqual("connect", error.Data["COSMIC.NativeStage"]);
        Assert.IsInstanceOfType(error.InnerException, typeof(WebSocketException));
        Assert.AreEqual(3, relay.Attempts);
    }

    [DataTestMethod]
    [DataRow(400)]
    [DataRow(403)]
    [DataRow(429)]
    [DataRow(500)]
    [DataRow(502)]
    [DataRow(504)]
    public async Task OtherHandshakeErrorsKeepTheirStatusAndAreNotRetried(int status)
    {
        var expected = (HttpStatusCode)status;
        await using var relay = new LoopbackRelay(expected);
        using var invoker = new HttpMessageInvoker(new SocketsHttpHandler { UseProxy = false });

        var error = await Assert.ThrowsExceptionAsync<HttpRequestException>(() =>
            NostrPublicRelayRead.ConnectWithBackoffAsync(invoker, relay.Uri, relay.Token));

        Assert.AreEqual(expected, error.StatusCode);
        Assert.AreEqual("connect", error.Data["COSMIC.NativeStage"]);
        Assert.IsInstanceOfType(error.InnerException, typeof(WebSocketException));
        Assert.AreEqual(1, relay.Attempts);
    }

    private sealed class LoopbackRelay : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15));
        private readonly Task server;
        private int attempts;

        public LoopbackRelay(params HttpStatusCode[] responses)
        {
            listener.Start();
            Uri = new Uri($"ws://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
            server = ServeAsync(responses);
        }

        public Uri Uri { get; }
        public CancellationToken Token => deadline.Token;
        public int Attempts => Volatile.Read(ref attempts);

        private async Task ServeAsync(HttpStatusCode[] responses)
        {
            try
            {
                // Stay available after exhausting the script so an unexpected retry is counted.
                while (true)
                {
                    using var client = await listener.AcceptTcpClientAsync(Token);
                    var index = Interlocked.Increment(ref attempts) - 1;
                    Assert.IsTrue(index < responses.Length, "Unexpected WebSocket handshake");
                    using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                    Assert.AreEqual("GET / HTTP/1.1", await reader.ReadLineAsync(Token));
                    string? key = null;
                    while (await reader.ReadLineAsync(Token) is { Length: > 0 } line)
                    {
                        const string header = "Sec-WebSocket-Key:";
                        if (line.StartsWith(header, StringComparison.OrdinalIgnoreCase))
                            key = line[header.Length..].Trim();
                    }
                    Assert.IsFalse(string.IsNullOrEmpty(key), "Expected a genuine WebSocket upgrade request");

                    var status = responses[index];
                    if (status == HttpStatusCode.SwitchingProtocols)
                    {
                        // RFC 6455 specifies SHA-1 for the upgrade challenge response.
                        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(
                            key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                        await WriteAsync(stream, $"HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: {accept}\r\n\r\n");
                        await Task.Delay(Timeout.InfiniteTimeSpan, Token);
                    }
                    else
                    {
                        await WriteAsync(stream, $"HTTP/1.1 {(int)status} {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    }
                }
            }
            catch (OperationCanceledException) when (Token.IsCancellationRequested) { }
        }

        private ValueTask WriteAsync(NetworkStream stream, string response) =>
            stream.WriteAsync(Encoding.ASCII.GetBytes(response), Token);

        public async ValueTask DisposeAsync()
        {
            deadline.Cancel();
            try { await server; }
            finally
            {
                listener.Stop();
                deadline.Dispose();
            }
        }
    }
}

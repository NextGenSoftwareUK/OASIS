using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>
    /// The ONET listener holds the frames of senders it has not yet verified. What it holds is counted by the bytes that
    /// have arrived, not by the length a sender declares, and is capped overall and per source address: once a source has
    /// used its part, that source is told the node is busy while every other source is still served, a sender that declares
    /// a frame and sends nothing holds nothing, and one that sends too slowly is dropped. Uses the real listener over TCP.
    /// </summary>
    public class ONETInboundFrameBudgetTests
    {
        private const int LargestFrame = 4 * 1024 * 1024;
        private const int Mb = 1024 * 1024;

        private sealed class Listener : IDisposable
        {
            private readonly ONETProtocol _protocol = new ONETProtocol(storageProvider: null);
            private readonly List<TcpClient> _clients = new();
            private readonly MethodInfo _stop;
            public int Port { get; } = GetFreeTcpPort();
            public ONETProtocol Protocol => _protocol;

            public Listener()
            {
                _protocol.GetType().GetProperty("ListenPort")!.SetValue(_protocol, Port);
                _protocol.GetType().GetMethod("StartPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_protocol, null);
                _stop = _protocol.GetType().GetMethod("StopPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            }

            /// <summary>Declares the largest frame and sends <paramref name="bodyBytes"/> of it, then stalls.</summary>
            public async Task<TcpClient> SendPartialFrameAsync(int bodyBytes, string from = "127.0.0.1")
            {
                var client = new TcpClient(new IPEndPoint(IPAddress.Parse(from), 0));
                _clients.Add(client);
                await client.ConnectAsync(IPAddress.Loopback, Port);
                var data = new byte[4 + bodyBytes];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data, LargestFrame);
                await client.GetStream().WriteAsync(data, 0, data.Length);
                return client;
            }

            public void Dispose()
            {
                foreach (var client in _clients) client.Dispose();
                _stop.Invoke(_protocol, null);
            }
        }

        [Fact]
        public async Task Listener_OnceOneSourceHasUsedItsPart_TellsThatSourceItIsBusy()
        {
            using var listener = new Listener();
            await Task.Delay(200);
            string? busyReply = null;
            var holding = 0;
            for (var i = 0; i < 6 && busyReply == null; i++)
            {
                var client = await listener.SendPartialFrameAsync(3 * Mb);
                busyReply = await TryReadReplyAsync(client.GetStream(), TimeSpan.FromSeconds(2));
                if (busyReply == null) holding++;
            }

            busyReply.Should().Contain("ONET_BUSY");
            holding.Should().BeGreaterThan(0);
            listener.Protocol.PendingInboundFrameBytes.Should().BeLessThanOrEqualTo(ONETProtocol.MaxPendingInboundFrameBytesPerSource);
        }

        [Fact]
        public async Task Listener_ASenderThatDeclaresAFrameAndSendsNothing_HoldsNothing()
        {
            using var listener = new Listener();
            await Task.Delay(200);
            for (var i = 0; i < 20; i++)
                await listener.SendPartialFrameAsync(0);
            await Task.Delay(300);

            listener.Protocol.PendingInboundFrameBytes.Should().Be(0);
        }

        [Fact]
        public async Task Listener_WhenAnUnverifiedSenderGoesAway_ItsShareOfTheAllowanceIsReturned()
        {
            using var listener = new Listener();
            await Task.Delay(200);
            for (var round = 0; round < 3; round++)
            {
                var batch = new List<TcpClient>();
                for (var i = 0; i < 2; i++)
                    batch.Add(await listener.SendPartialFrameAsync(2 * Mb));

                await WaitUntilAsync(() => listener.Protocol.PendingInboundFrameBytes == 4L * Mb, TimeSpan.FromSeconds(5));
                foreach (var client in batch) client.Dispose();
                await WaitUntilAsync(() => listener.Protocol.PendingInboundFrameBytes == 0, TimeSpan.FromSeconds(8));
            }
        }

        [Fact]
        public async Task Listener_WhenOneSourceHasUsedItsPart_AnotherSourceIsStillServed()
        {
            using var listener = new Listener();
            await Task.Delay(200);
            for (var i = 0; i < 4; i++)
                await listener.SendPartialFrameAsync(2 * Mb);
            await WaitUntilAsync(() => listener.Protocol.PendingInboundFrameBytes == ONETProtocol.MaxPendingInboundFrameBytesPerSource,
                TimeSpan.FromSeconds(5));
            var refused = await listener.SendPartialFrameAsync(1 * Mb);
            (await TryReadReplyAsync(refused.GetStream(), TimeSpan.FromSeconds(2))).Should().Contain("ONET_BUSY");
            var before = listener.Protocol.PendingInboundFrameBytes;

            var other = await listener.SendPartialFrameAsync(1 * Mb, from: "127.0.0.2");

            (await TryReadReplyAsync(other.GetStream(), TimeSpan.FromMilliseconds(750)))
                .Should().BeNull("one source's slow frames must not leave other senders refused");
            await WaitUntilAsync(() => listener.Protocol.PendingInboundFrameBytes >= before + 1L * Mb, TimeSpan.FromSeconds(5));
        }

        [Fact]
        public async Task Listener_ASenderThatSendsTooSlowly_IsDropped()
        {
            using var listener = new Listener();
            await Task.Delay(200);
            var client = await listener.SendPartialFrameAsync(64 * 1024);
            var stream = client.GetStream();
            var trickle = new byte[100];
            string? reply = null;
            for (var i = 0; i < 20 && reply == null; i++)
            {
                try { await stream.WriteAsync(trickle, 0, trickle.Length); } catch (IOException) { break; }
                reply = await TryReadReplyAsync(stream, TimeSpan.FromMilliseconds(300));
            }

            reply.Should().Contain("ONET_FRAME_TOO_SLOW");
            await WaitUntilAsync(() => listener.Protocol.PendingInboundFrameBytes == 0, TimeSpan.FromSeconds(5));
        }

        private static async Task<string?> TryReadReplyAsync(NetworkStream stream, TimeSpan wait)
        {
            using var timeout = new CancellationTokenSource(wait);
            var buffer = new byte[64];
            try
            {
                var read = await stream.ReadAsync(buffer, 0, buffer.Length, timeout.Token);
                return read == 0 ? "(closed)" : Encoding.UTF8.GetString(buffer, 0, read);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan limit)
        {
            var deadline = DateTime.UtcNow + limit;
            while (!condition())
            {
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("The listener did not reach the expected state in time.");
                await Task.Delay(25);
            }
        }

        private static int GetFreeTcpPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}

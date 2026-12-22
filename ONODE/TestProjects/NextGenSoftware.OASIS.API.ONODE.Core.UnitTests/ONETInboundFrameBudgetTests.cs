using System;
using System.Collections.Generic;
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
    /// The ONET listener holds the frames of senders it has not yet verified. Their total size is capped, and so is what one
    /// source address may hold of it: once a source has used its part, that source is told the node is busy at once instead
    /// of the node setting aside another frame's worth of memory for it, while every other source is still served. Uses the
    /// real listener over TCP.
    /// </summary>
    public class ONETInboundFrameBudgetTests
    {
        private const int LargestFrame = 4 * 1024 * 1024;

        [Fact]
        public async Task Listener_OnceUnverifiedFramesFillTheAllowance_TellsTheNextSenderItIsBusy()
        {
            var protocol = new ONETProtocol(storageProvider: null);
            var port = GetFreeTcpPort();
            protocol.GetType().GetProperty("ListenPort")!.SetValue(protocol, port);
            var start = protocol.GetType().GetMethod("StartPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var stop = protocol.GetType().GetMethod("StopPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            start.Invoke(protocol, null);
            var held = new List<TcpClient>();

            try
            {
                await Task.Delay(200);
                string? busyReply = null;
                int sendersBeforeBusy = 0;

                // Each sender declares the largest frame and then sends nothing more, so the listener keeps waiting
                // for the rest of it. Without a shared cap every one of them gets a 4 MB buffer.
                for (int i = 0; i < 16 && busyReply == null; i++)
                {
                    var client = new TcpClient();
                    held.Add(client);
                    await client.ConnectAsync(IPAddress.Loopback, port);
                    var stream = client.GetStream();
                    var header = new byte[4];
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, LargestFrame);
                    await stream.WriteAsync(header, 0, header.Length);

                    busyReply = await TryReadReplyAsync(stream, TimeSpan.FromMilliseconds(750));
                    if (busyReply == null)
                        sendersBeforeBusy++;
                }

                busyReply.Should().NotBeNull("the listener must refuse a sender once unverified frames use the shared allowance");
                busyReply.Should().Contain("ONET_BUSY");
                sendersBeforeBusy.Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(2,
                    "one source may hold at most 8 MB of unverified frames");
            }
            finally
            {
                foreach (var client in held)
                    client.Dispose();
                stop.Invoke(protocol, null);
            }
        }

        [Fact]
        public async Task Listener_WhenAnUnverifiedSenderGoesAway_ItsShareOfTheAllowanceIsReturned()
        {
            var protocol = new ONETProtocol(storageProvider: null);
            var port = GetFreeTcpPort();
            protocol.GetType().GetProperty("ListenPort")!.SetValue(protocol, port);
            var start = protocol.GetType().GetMethod("StartPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var stop = protocol.GetType().GetMethod("StopPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            start.Invoke(protocol, null);

            try
            {
                await Task.Delay(200);
                for (int round = 0; round < 3; round++)
                {
                    var batch = new List<TcpClient>();
                    for (int i = 0; i < 2; i++)
                    {
                        var client = new TcpClient();
                        batch.Add(client);
                        await client.ConnectAsync(IPAddress.Loopback, port);
                        var header = new byte[4];
                        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, LargestFrame);
                        await client.GetStream().WriteAsync(header, 0, header.Length);
                    }

                    await WaitUntilAsync(() => protocol.PendingInboundFrameBytes == 2L * LargestFrame, TimeSpan.FromSeconds(5));
                    foreach (var client in batch)
                        client.Dispose();
                    await WaitUntilAsync(() => protocol.PendingInboundFrameBytes == 0, TimeSpan.FromSeconds(5));
                }

                protocol.PendingInboundFrameBytes.Should().Be(0);
            }
            finally
            {
                stop.Invoke(protocol, null);
            }
        }

        [Fact]
        public async Task Listener_WhenOneSourceHasUsedItsPart_AnotherSourceIsStillServed()
        {
            var protocol = new ONETProtocol(storageProvider: null);
            var port = GetFreeTcpPort();
            protocol.GetType().GetProperty("ListenPort")!.SetValue(protocol, port);
            var start = protocol.GetType().GetMethod("StartPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var stop = protocol.GetType().GetMethod("StopPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            start.Invoke(protocol, null);
            var held = new List<TcpClient>();

            try
            {
                await Task.Delay(200);
                // One source fills its part with slow frames, then is refused.
                for (int i = 0; i < 2; i++)
                {
                    var client = new TcpClient();
                    held.Add(client);
                    await client.ConnectAsync(IPAddress.Loopback, port);
                    var header = new byte[4];
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, LargestFrame);
                    await client.GetStream().WriteAsync(header, 0, header.Length);
                }
                await WaitUntilAsync(() => protocol.PendingInboundFrameBytes == 2L * LargestFrame, TimeSpan.FromSeconds(5));
                var refused = new TcpClient();
                held.Add(refused);
                await refused.ConnectAsync(IPAddress.Loopback, port);
                var refusedHeader = new byte[4];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(refusedHeader, LargestFrame);
                await refused.GetStream().WriteAsync(refusedHeader, 0, refusedHeader.Length);
                (await TryReadReplyAsync(refused.GetStream(), TimeSpan.FromMilliseconds(750))).Should().Contain("ONET_BUSY");

                // A second source address is not told the node is busy: its frame is held like any other.
                var other = new TcpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
                held.Add(other);
                await other.ConnectAsync(IPAddress.Loopback, port);
                var otherHeader = new byte[4];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(otherHeader, LargestFrame);
                await other.GetStream().WriteAsync(otherHeader, 0, otherHeader.Length);
                (await TryReadReplyAsync(other.GetStream(), TimeSpan.FromMilliseconds(750)))
                    .Should().BeNull("one source's slow frames must not leave other senders refused");
                await WaitUntilAsync(() => protocol.PendingInboundFrameBytes == 3L * LargestFrame, TimeSpan.FromSeconds(5));
            }
            finally
            {
                foreach (var client in held)
                    client.Dispose();
                stop.Invoke(protocol, null);
            }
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

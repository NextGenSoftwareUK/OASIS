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
    /// The ONET listener holds the frames of senders it has not yet verified. Their total size is capped: once frames
    /// declaring the largest allowed size have used the shared allowance, the next sender is told the node is busy at
    /// once instead of the node setting aside another frame's worth of memory for it. Uses the real listener over TCP.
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
                sendersBeforeBusy.Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(8,
                    "at most 32 MB of unverified frames may be held at once");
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
                    for (int i = 0; i < 8; i++)
                    {
                        var client = new TcpClient();
                        batch.Add(client);
                        await client.ConnectAsync(IPAddress.Loopback, port);
                        var header = new byte[4];
                        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, LargestFrame);
                        await client.GetStream().WriteAsync(header, 0, header.Length);
                    }

                    await WaitUntilAsync(() => protocol.PendingInboundFrameBytes == 8L * LargestFrame, TimeSpan.FromSeconds(5));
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

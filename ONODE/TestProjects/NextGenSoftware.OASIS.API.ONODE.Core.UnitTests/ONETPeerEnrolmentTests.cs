using System;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>
    /// A peer is enrolled (connected, routed, a consensus member) only after it answers at its address with the key whose
    /// SHA-256 is its node id, whether or not that key was already registered.
    /// </summary>
    public class ONETPeerEnrolmentTests
    {
        private static ONETProtocol RunningProtocol()
        {
            var protocol = new ONETProtocol(storageProvider: null);
            typeof(ONETProtocol).GetField("_isNetworkRunning", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(protocol, true);
            return protocol;
        }

        private static (string NodeId, string PublicKey) NewIdentity()
        {
            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var publicKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
            return (ONETSecurity.DeriveNodeId(publicKey)!, publicKey);
        }

        [Fact]
        public async Task ConnectToNode_WithAPreRegisteredKey_DoesNotEnrolAnAddressNobodyAnswersAt()
        {
            var protocol = RunningProtocol();
            var (nodeId, publicKey) = NewIdentity();
            protocol.RegisterNodePublicKey(nodeId, publicKey).Should().BeTrue();

            // Nothing listens on this loopback port, which is free when the listener below is stopped.
            var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            var port = ((IPEndPoint)free.LocalEndpoint).Port;
            free.Stop();

            var result = await protocol.ConnectToNodeAsync(nodeId, $"127.0.0.1:{port}");

            result.IsError.Should().BeTrue("the address was never reached, so it must not become a peer");
            protocol.ConnectedNodesSnapshot.Should().NotContain(n => n.Id == nodeId);
        }

        [Fact]
        public async Task ConnectToNode_WhenThePeerAnswersWithAnotherKey_IsRefused()
        {
            var protocol = RunningProtocol();
            var (nodeId, publicKey) = NewIdentity();
            var (_, otherKey) = NewIdentity();
            protocol.RegisterNodePublicKey(nodeId, publicKey).Should().BeTrue();

            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var serve = AnswerOnceAsync(listener, otherKey);
            try
            {
                var result = await protocol.ConnectToNodeAsync(nodeId, $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");

                result.IsError.Should().BeTrue();
                protocol.ConnectedNodesSnapshot.Should().NotContain(n => n.Id == nodeId);
            }
            finally
            {
                listener.Stop();
                await serve;
            }
        }

        [Fact]
        public async Task ConnectToNode_WhenThePeerAnswersWithItsKey_IsEnrolled()
        {
            var protocol = RunningProtocol();
            var (nodeId, publicKey) = NewIdentity();

            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var serve = AnswerOnceAsync(listener, publicKey);
            try
            {
                var result = await protocol.ConnectToNodeAsync(nodeId, $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");

                result.IsError.Should().BeFalse(result.Message);
                protocol.ConnectedNodesSnapshot.Should().Contain(n => n.Id == nodeId);
            }
            finally
            {
                listener.Stop();
                await serve;
            }
        }

        private static async Task AnswerOnceAsync(TcpListener listener, string key)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                var stream = client.GetStream();
                var buffer = new byte[256];
                await stream.ReadAsync(buffer, 0, buffer.Length);
                var reply = Encoding.UTF8.GetBytes(ONETProtocol.KeyRequestLine + " " + key + "\n");
                await stream.WriteAsync(reply, 0, reply.Length);
            }
            catch (Exception ex) when (ex is ObjectDisposedException || ex is SocketException || ex is InvalidOperationException) { }
        }
    }
}

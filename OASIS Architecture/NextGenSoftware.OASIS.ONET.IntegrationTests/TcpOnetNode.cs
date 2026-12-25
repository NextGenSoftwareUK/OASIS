using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.ONET;

namespace OASIS.TestSupport
{
    /// <summary>Which loopback port each node listens on.</summary>
    public sealed class TcpOnetNetwork
    {
        public ConcurrentDictionary<string, int> Ports { get; } = new ConcurrentDictionary<string, int>();
    }

    /// <summary>A node with a real P-256 identity whose messages cross 127.0.0.1 TCP as JSON. Signed: Tess (Claude).</summary>
    public sealed class TcpOnetNode : IONETApplicationMessageChannel, IDisposable
    {
        private readonly TcpOnetNetwork _network;
        private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        public TcpOnetNode(TcpOnetNetwork network)
        {
            _network = network;
            var publicKey = _key.ExportSubjectPublicKeyInfo();
            PublicKey = Convert.ToBase64String(publicKey);
            LocalNodeId = HyperDrivePeerBindingProof.DeriveNodeId(publicKey);
            _listener.Start();
            network.Ports[LocalNodeId] = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptAsync);
            Endpoint = new ONETRequestResponseEndpoint(this);
        }

        public string LocalNodeId { get; }
        public string PublicKey { get; }
        public ONETRequestResponseEndpoint Endpoint { get; }
        public event EventHandler<ONETApplicationMessage> MessageReceived;

        public Task<OASISResult<string>> SignAsync(string message, CancellationToken cancellationToken) =>
            Task.FromResult(new OASISResult<string>(Convert.ToBase64String(
                _key.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256))));

        public async Task<ONETCapabilityAdvertisement> AdvertiseAsync(ONETNodeProfile profile, DateTime issuedUtc,
            params string[] services)
        {
            var created = await ONETCapabilityProof.CreateAsync(LocalNodeId, PublicKey, profile, services,
                Array.Empty<ONETProviderCapability>(), issuedUtc, TimeSpan.FromMinutes(5), SignAsync, CancellationToken.None);
            if (created.IsError) throw new InvalidOperationException(created.Message);
            return created.Result;
        }

        public async Task<OASISResult<bool>> SendAsync(ONETApplicationMessage message, CancellationToken cancellationToken)
        {
            if (!_network.Ports.TryGetValue(message.TargetNodeId, out var port))
                return new OASISResult<bool> { IsError = true, Message = "Unknown node." };
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
                var bytes = JsonSerializer.SerializeToUtf8Bytes(message);
                await client.GetStream().WriteAsync(bytes, cancellationToken);
                return new OASISResult<bool>(true);
            }
            catch (SocketException ex)
            {
                return new OASISResult<bool> { IsError = true, Message = ex.Message };
            }
        }

        private async Task AcceptAsync()
        {
            while (true)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(); }
                catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException || ex is InvalidOperationException) { return; }
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        var buffer = new MemoryStream();
                        await client.GetStream().CopyToAsync(buffer);
                        MessageReceived?.Invoke(this, JsonSerializer.Deserialize<ONETApplicationMessage>(buffer.ToArray()));
                    }
                });
            }
        }

        /// <summary>Serves the hosted sync operation from the given feed.</summary>
        public void ServeSync(HostedSyncFeed feed)
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            Endpoint.RegisterHandler(ONETHyperDriveSyncTransport.OperationName, (context, _) =>
            {
                var request = JsonSerializer.Deserialize<SyncExchangeRequest>(context.PayloadJson, options);
                return Task.FromResult(new OASISResult<string>(JsonSerializer.Serialize(feed.Exchange(request), options)));
            });
        }

        public void Dispose()
        {
            Endpoint.Dispose();
            _listener.Stop();
            _network.Ports.TryRemove(LocalNodeId, out _);
            _key.Dispose();
        }
    }
}

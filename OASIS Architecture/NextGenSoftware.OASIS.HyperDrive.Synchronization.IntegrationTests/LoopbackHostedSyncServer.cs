using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;

namespace OASIS.TestSupport
{
    /// <summary>The three hosted sync routes on a real loopback HTTP listener. Signed: Tess (Claude).</summary>
    public sealed class LoopbackHostedSyncServer : IDisposable
    {
        private readonly HttpListener _listener = new HttpListener();
        private readonly ECDsa _hostKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        private readonly Task _loop;

        public LoopbackHostedSyncServer()
        {
            BaseAddress = new Uri($"http://localhost:{FreePort()}/");
            _listener.Prefixes.Add(BaseAddress.AbsoluteUri);
            _listener.Start();
            _loop = Task.Run(ServeAsync);
        }

        public Uri BaseAddress { get; }
        public HostedSyncFeed Feed { get; } = new HostedSyncFeed();
        public Guid AvatarId { get; set; } = Guid.NewGuid();
        public bool Unavailable { get; set; }
        public string BoundNodeId { get; private set; }
        public byte[] HostPublicKey => _hostKey.ExportSubjectPublicKeyInfo();

        public HttpHyperDriveSyncTransport CreateTransport() =>
            new HttpHyperDriveSyncTransport(new HttpClient { BaseAddress = BaseAddress, Timeout = TimeSpan.FromSeconds(30) });

        /// <summary>An address on loopback with nothing listening behind it.</summary>
        public static Uri DeadAddress() => new Uri($"http://127.0.0.1:{FreePort()}/");

        private static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private async Task ServeAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch (Exception ex) when (ex is HttpListenerException || ex is ObjectDisposedException) { return; }
                int status = 200;
                string body = "";
                try
                {
                    string json;
                    using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                        json = await reader.ReadToEndAsync();
                    if (Unavailable) status = 503;
                    else body = Route(context.Request.Url.AbsolutePath, json);
                    if (body == null) { status = 404; body = ""; }
                }
                catch (Exception ex)
                {
                    status = 500;
                    body = ex.ToString();
                }
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                context.Response.Close();
            }
        }

        private string Route(string path, string json)
        {
            switch (path)
            {
                case "/api/hyperdrive/sync/exchange":
                    var exchange = HyperDriveJson.Deserialize<SyncExchangeRequest>(json);
                    return HyperDriveJson.Serialize(new OASISResult<SyncExchangeResponse>(Feed.Exchange(exchange)));
                case "/api/hyperdrive/sync/onet-peer-binding":
                    var binding = HyperDriveJson.Deserialize<BindHyperDrivePeerRequest>(json);
                    bool valid = HyperDrivePeerBindingProof.Verify(AvatarId, binding.DeviceId, binding.NodeId,
                        Convert.FromBase64String(binding.PublicKey), Convert.FromBase64String(binding.Signature));
                    if (valid) BoundNodeId = binding.NodeId;
                    return HyperDriveJson.Serialize(new OASISResult<bool>(valid));
                case "/api/hyperdrive/sync/offline-session-grant":
                    var request = HyperDriveJson.Deserialize<IssueHyperDriveOfflineSessionGrantRequest>(json);
                    var now = DateTime.UtcNow;
                    var grant = new HyperDriveOfflineSessionGrant
                    {
                        GrantId = Guid.NewGuid().ToString("N"), AvatarId = AvatarId, DeviceId = request.DeviceId,
                        IssuedUtc = now, ExpiresUtc = now.AddMinutes(request.RequestedLifetimeMinutes),
                        Scopes = request.RequestedScopes
                    };
                    grant.Signature = HyperDriveOfflineSessionGrantProof.Sign(grant, _hostKey.ExportPkcs8PrivateKey());
                    return HyperDriveJson.Serialize(new OASISResult<HyperDriveOfflineSessionGrant>(grant));
                default:
                    return null;
            }
        }

        public void Dispose()
        {
            _listener.Close();
            _loop.Wait(TimeSpan.FromSeconds(5));
            _hostKey.Dispose();
        }
    }
}

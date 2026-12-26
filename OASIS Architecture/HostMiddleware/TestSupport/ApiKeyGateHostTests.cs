#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace NextGenSoftware.OASIS.API.HostMiddleware.TestSupport
{
    /// <summary>
    /// The API key gate as one host's shipping pipeline runs it, with Security.RequireApiKey on and a key set: the deploy
    /// health checks answer without the key, a protected route needs it, every keyless route of the host passes without it,
    /// and a WebSocket path is keyless only for a real upgrade. Each host's integration tests derive from this class, start
    /// the host once and list what the host must serve without a key. The gate reads the process-wide DNA, so derived
    /// classes run in a collection with parallel runs turned off.
    /// </summary>
    public abstract class ApiKeyGateHostTests : IDisposable
    {
        /// <summary>Text the gate's 401 reply always carries; a route's own 401 does not.</summary>
        public const string GateReply = "Include the X-OASIS-API-Key header with a valid key.";

        private const string Key = "host-gate-integration-test-key";

        private readonly bool _savedRequireApiKey;
        private readonly string? _savedApiKey;
        private readonly string? _savedEnvironmentKey;

        /// <param name="server">The started host.</param>
        protected ApiKeyGateHostTests(TestServer server)
        {
            Server = server;
            var security = global::NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.Security
                           ?? throw new InvalidOperationException("The host started without loading OASIS DNA, so the API key gate cannot be switched on.");

            _savedRequireApiKey = security.RequireApiKey;
            _savedApiKey = security.ApiKey;
            _savedEnvironmentKey = Environment.GetEnvironmentVariable("OASIS_API_KEY");

            Environment.SetEnvironmentVariable("OASIS_API_KEY", null);
            security.RequireApiKey = true;
            security.ApiKey = Key;
        }

        protected TestServer Server { get; }

        /// <summary>The host's name in <see cref="DeployHealthChecks"/> ("web4", "star", "web6" ... "web10").</summary>
        protected abstract string DeployHost { get; }

        /// <summary>A GET route that needs the key.</summary>
        protected abstract string ProtectedPath { get; }

        /// <summary>Requests the host serves without a key (beyond its health path). The reply may be any status except the gate's.</summary>
        protected abstract IEnumerable<(HttpMethod Method, string Path)> KeylessRequests { get; }

        /// <summary>WebSocket endpoints that sign the caller in themselves: an upgrade needs no key, any other request does.</summary>
        protected virtual IEnumerable<string> KeylessWebSocketPaths => Array.Empty<string>();

        /// <summary>WebSocket endpoints that stay behind the gate even for an upgrade.</summary>
        protected virtual IEnumerable<string> GatedWebSocketPaths => Array.Empty<string>();

        public void Dispose()
        {
            var security = global::NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.Security;
            if (security != null)
            {
                security.RequireApiKey = _savedRequireApiKey;
                security.ApiKey = _savedApiKey;
            }

            Environment.SetEnvironmentVariable("OASIS_API_KEY", _savedEnvironmentKey);
        }

        [Fact]
        public async Task EveryDeployHealthCheckAnswersWithoutTheKey()
        {
            IReadOnlyList<DeployHealthProbe> probes = DeployHealthChecks.ForHost(DeployHost);
            Assert.NotEmpty(probes);

            foreach (DeployHealthProbe probe in probes)
            {
                var (status, body) = await SendAsync(HttpMethod.Get, probe.Path, key: null);
                Assert.True(status == HttpStatusCode.OK, $"{probe.Source} probes {probe.Path}, which answered {(int)status} without the key: {body}");
            }
        }

        [Fact]
        public async Task AProtectedRouteNeedsTheKey()
        {
            var (missing, missingBody) = await SendAsync(HttpMethod.Get, ProtectedPath, key: null);
            Assert.Equal(HttpStatusCode.Unauthorized, missing);
            Assert.Contains(GateReply, missingBody);

            var (wrong, wrongBody) = await SendAsync(HttpMethod.Get, ProtectedPath, key: Key + "x");
            Assert.Equal(HttpStatusCode.Unauthorized, wrong);
            Assert.Contains(GateReply, wrongBody);

            var (_, rightBody) = await SendAsync(HttpMethod.Get, ProtectedPath, key: Key);
            Assert.DoesNotContain(GateReply, rightBody);
        }

        [Fact]
        public async Task EveryKeylessRouteOfTheHostPassesTheGateWithoutTheKey()
        {
            foreach (var (method, path) in KeylessRequests)
            {
                var (status, body) = await SendAsync(method, path, key: null);
                Assert.False(body.Contains(GateReply, StringComparison.Ordinal), $"{method} {path} was refused by the gate ({(int)status}).");
            }
        }

        [Fact]
        public async Task ASocketPathIsKeylessOnlyForAWebSocketUpgrade()
        {
            foreach (string path in KeylessWebSocketPaths)
            {
                var (_, upgradeBody) = await UpgradeAsync(path);
                Assert.False(upgradeBody.Contains(GateReply, StringComparison.Ordinal), $"The WebSocket upgrade to {path} was refused by the gate.");

                var (status, body) = await SendAsync(HttpMethod.Post, path + "/not-an-upgrade", key: null);
                Assert.Equal(HttpStatusCode.Unauthorized, status);
                Assert.Contains(GateReply, body);
            }

            foreach (string path in GatedWebSocketPaths)
            {
                var (status, body) = await UpgradeAsync(path);
                Assert.Equal((int)HttpStatusCode.Unauthorized, status);
                Assert.Contains(GateReply, body);
            }
        }

        protected async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string path, string? key)
        {
            using HttpClient client = Server.CreateClient();
            using var request = new HttpRequestMessage(method, path);
            if (method == HttpMethod.Post || method == HttpMethod.Put)
                request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            if (key != null)
                request.Headers.Add("X-OASIS-API-Key", key);

            using HttpResponseMessage response = await client.SendAsync(request);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        // A WebSocket handshake with no key, carried only by the request headers, as the gate reads it. No WebSocket feature
        // is added, so a gate that asked the server whether the request is an upgrade would refuse it and fail the test. The
        // reply's status and body are read back (a WebSocket client would only see the status of a refused handshake).
        private async Task<(int Status, string Body)> UpgradeAsync(string path)
        {
            HttpContext context = await Server.SendAsync(c =>
            {
                c.Request.Method = HttpMethods.Get;
                c.Request.Path = path;
                c.Request.Headers["Connection"] = "Upgrade";
                c.Request.Headers["Upgrade"] = "websocket";
                c.Request.Headers["Sec-WebSocket-Version"] = "13";
                c.Request.Headers["Sec-WebSocket-Key"] = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            });

            using var reader = new StreamReader(context.Response.Body);
            return (context.Response.StatusCode, await reader.ReadToEndAsync());
        }
    }
}

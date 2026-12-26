using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.Security
{
    /// <summary>These tests switch the process-wide DNA key gate on, so nothing else may run beside them.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class ApiKeyGateCollection
    {
        public const string Name = "WEB4 API key gate";
    }

    /// <summary>
    /// The shipping WEB4 startup runs the shared API key gate: with Security.RequireApiKey on and a key set, a protected
    /// route needs the X-OASIS-API-Key header. The route used here also needs a signed-in avatar, so a request that
    /// passes the gate gets the route's own 401, which says to log in, instead of the gate's.
    /// </summary>
    [Collection(ApiKeyGateCollection.Name)]
    public sealed class ApiKeyGateTests : IDisposable
    {
        private const string Key = "web4-integration-test-key";
        private const string ProtectedRoute = "/api/stats/get-stats-for-current-logged-in-avatar";
        private const string GateReply = "Include the X-OASIS-API-Key header with a valid key.";
        private const string RouteReply = "Try Logging In First";

        private readonly ApiKeyGateWebAppFactory _factory = new();
        private readonly HttpClient _client;
        private readonly bool _savedRequireApiKey;
        private readonly string _savedApiKey;
        private readonly string? _savedEnvironmentKey;

        public ApiKeyGateTests()
        {
            // Starting the host runs the shipping Startup, which loads the DNA the gate reads on every request.
            _client = _factory.CreateClient();
            var security = global::NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA.OASIS.Security;
            _savedRequireApiKey = security.RequireApiKey;
            _savedApiKey = security.ApiKey;
            _savedEnvironmentKey = Environment.GetEnvironmentVariable("OASIS_API_KEY");

            Environment.SetEnvironmentVariable("OASIS_API_KEY", null);
            security.RequireApiKey = true;
            security.ApiKey = Key;
        }

        public void Dispose()
        {
            var security = global::NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.Security;
            if (security != null)
            {
                security.RequireApiKey = _savedRequireApiKey;
                security.ApiKey = _savedApiKey;
            }
            Environment.SetEnvironmentVariable("OASIS_API_KEY", _savedEnvironmentKey);
            _client.Dispose();
            _factory.Dispose();
        }

        private async Task<(HttpStatusCode Status, string Body)> GetAsync(string? key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ProtectedRoute);
            if (key != null)
                request.Headers.Add("X-OASIS-API-Key", key);
            using var response = await _client.SendAsync(request);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task AProtectedRouteWithoutTheKeyIsRefusedByTheGate()
        {
            var (status, body) = await GetAsync(null);
            Assert.Equal(HttpStatusCode.Unauthorized, status);
            Assert.Contains(GateReply, body);
        }

        [Fact]
        public async Task AWrongKeyIsRefusedByTheGate()
        {
            var (status, body) = await GetAsync(Key + "x");
            Assert.Equal(HttpStatusCode.Unauthorized, status);
            Assert.Contains(GateReply, body);
        }

        [Fact]
        public async Task TheConfiguredKeyPassesTheGate()
        {
            var (status, body) = await GetAsync(Key);
            Assert.Equal(HttpStatusCode.Unauthorized, status);
            Assert.DoesNotContain(GateReply, body);
            Assert.Contains(RouteReply, body);
        }
    }

    /// <summary>The shipping WEB4 host with its background services left out (they are not needed to serve a request).</summary>
    public sealed class ApiKeyGateWebAppFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
        }
    }
}

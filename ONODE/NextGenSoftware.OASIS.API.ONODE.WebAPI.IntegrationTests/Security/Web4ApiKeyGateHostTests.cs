using System.Collections.Generic;
using System.Net.Http;
using NextGenSoftware.OASIS.API.HostMiddleware.TestSupport;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.Security
{
    /// <summary>
    /// The shared API key gate in the shipping WEB4 pipeline: Railway's and Docker's health check, Stripe's webhooks, the
    /// OLAND checkout return and NFT metadata, and every OpenID Connect route answer without the key, because Stripe,
    /// browsers, marketplaces and relying parties cannot send it. The WebSocket endpoints sign the caller in themselves, so
    /// only an upgrade to them is keyless.
    /// </summary>
    [Collection(ApiKeyGateCollection.Name)]
    public sealed class Web4ApiKeyGateHostTests : ApiKeyGateHostTests, IClassFixture<ApiKeyGateWebAppFactory>
    {
        public Web4ApiKeyGateHostTests(ApiKeyGateWebAppFactory factory) : base(factory.Server) { }

        protected override string DeployHost => "web4";

        protected override string ProtectedPath => "/api/stats/get-stats-for-current-logged-in-avatar";

        protected override IEnumerable<(HttpMethod Method, string Path)> KeylessRequests => new[]
        {
            (HttpMethod.Post, "/api/avatar/register"),
            (HttpMethod.Post, "/api/avatar/authenticate"),
            (HttpMethod.Post, "/api/avatar/verify-email"),
            (HttpMethod.Post, "/api/avatar/forgot-password"),
            (HttpMethod.Post, "/api/avatar/validate-reset-token"),
            (HttpMethod.Post, "/api/avatar/reset-password"),
            (HttpMethod.Get, "/swagger/index.html"),
            (HttpMethod.Get, "/api/health/health"),
            (HttpMethod.Post, "/api/subscription/webhooks/stripe"),
            (HttpMethod.Post, "/api/oland/webhooks/stripe"),
            (HttpMethod.Get, "/api/oland/checkout-return"),
            (HttpMethod.Get, "/api/oland/nft-metadata/no-such-order"),
            (HttpMethod.Get, "/.well-known/openid-configuration"),
            (HttpMethod.Get, "/oauth/jwks"),
            (HttpMethod.Get, "/oauth/authorize"),
            (HttpMethod.Post, "/oauth/token"),
            (HttpMethod.Get, "/oauth/userinfo"),
        };

        protected override IEnumerable<string> KeylessWebSocketPaths => new[] { "/ws/onode", "/ws/messaging" };
    }

    /// <summary>Every deploy file that health-checks a host is mapped to that host, so each host's gate tests see its probes.</summary>
    public sealed class DeployHealthCheckCoverageTests
    {
        [Fact]
        public void EveryDeployHealthCheckBelongsToAKnownHost()
            => Assert.Empty(DeployHealthChecks.UnmappedSources());

        [Fact]
        public void EveryMappedDeployFileStillHasItsHealthCheck()
            => Assert.Empty(DeployHealthChecks.MissingSources());
    }
}

using Microsoft.AspNetCore.Mvc.Testing;
using NextGenSoftware.OASIS.API.HostMiddleware.TestSupport;
using Xunit;

namespace NextGenSoftware.OASIS.Web8.WebAPI.IntegrationTests
{
    /// <summary>Tests that change process-wide state (environment variables or the loaded OASIS DNA) run one at a time.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class ProcessStateCollection
    {
        public const string Name = "WEB8 process-wide state";
    }

    /// <summary>
    /// The shared API key gate in the shipping WEB8 pipeline (the WEB8 OASIS Inter-Galactic Layer API): the deploy health check and Swagger answer
    /// without the key, and every other route needs it.
    /// </summary>
    [Collection(ProcessStateCollection.Name)]
    public sealed class Web8ApiKeyGateHostTests : ApiKeyGateHostTests, IClassFixture<WebApplicationFactory<Program>>
    {
        public Web8ApiKeyGateHostTests(WebApplicationFactory<Program> factory) : base(factory.Server) { }

        protected override string DeployHost => "web8";

        protected override string ProtectedPath => "/v1/mesh/nodes";

        protected override IEnumerable<(HttpMethod Method, string Path)> KeylessRequests => new[]
        {
            (HttpMethod.Get, "/health"),
            (HttpMethod.Get, "/swagger/index.html"),
        };
    }
}

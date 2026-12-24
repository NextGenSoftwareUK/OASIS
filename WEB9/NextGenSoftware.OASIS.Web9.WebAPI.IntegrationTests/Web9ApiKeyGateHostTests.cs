using Microsoft.AspNetCore.Mvc.Testing;
using NextGenSoftware.OASIS.API.HostMiddleware.TestSupport;
using Xunit;

namespace NextGenSoftware.OASIS.Web9.WebAPI.IntegrationTests
{
    /// <summary>Tests that change process-wide state (environment variables or the loaded OASIS DNA) run one at a time.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class ProcessStateCollection
    {
        public const string Name = "WEB9 process-wide state";
    }

    /// <summary>
    /// The shared API key gate in the shipping WEB9 pipeline (the WEB9 OASIS Singularity Layer API): the deploy health check and Swagger answer
    /// without the key, and every other route needs it.
    /// </summary>
    [Collection(ProcessStateCollection.Name)]
    public sealed class Web9ApiKeyGateHostTests : ApiKeyGateHostTests, IClassFixture<WebApplicationFactory<Program>>
    {
        public Web9ApiKeyGateHostTests(WebApplicationFactory<Program> factory) : base(factory.Server) { }

        protected override string DeployHost => "web9";

        protected override string ProtectedPath => "/v1/singularity/status";

        protected override IEnumerable<(HttpMethod Method, string Path)> KeylessRequests => new[]
        {
            (HttpMethod.Get, "/health"),
            (HttpMethod.Get, "/swagger/index.html"),
        };
    }
}

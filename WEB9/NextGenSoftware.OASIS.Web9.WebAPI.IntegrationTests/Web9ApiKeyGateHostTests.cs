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

    /// <summary>The shipping host, booted from the same test DNA as every other test in this assembly.</summary>
    public sealed class Web9TestDnaFactory : WebApplicationFactory<Program>
    {
        public Web9TestDnaFactory() => TestHost.UseTestDna();
    }

    /// <summary>
    /// The shared API key gate in the shipping WEB9 pipeline (the WEB9 OASIS Singularity Layer API): the deploy health check and Swagger answer
    /// without the key, and every other route needs it.
    /// </summary>
    [Collection(ProcessStateCollection.Name)]
    public sealed class Web9ApiKeyGateHostTests : ApiKeyGateHostTests, IClassFixture<Web9TestDnaFactory>
    {
        public Web9ApiKeyGateHostTests(Web9TestDnaFactory factory) : base(factory.Server) { }

        protected override string DeployHost => "web9";

        protected override string ProtectedPath => "/v1/singularity/status";

        protected override IEnumerable<(HttpMethod Method, string Path)> KeylessRequests => new[]
        {
            (HttpMethod.Get, "/health"),
            (HttpMethod.Get, "/swagger/index.html"),
        };
    }
}

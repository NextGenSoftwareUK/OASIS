using Microsoft.AspNetCore.Mvc.Testing;
using NextGenSoftware.OASIS.API.HostMiddleware.TestSupport;
using Xunit;

namespace NextGenSoftware.OASIS.Web7.WebAPI.IntegrationTests
{
    /// <summary>Tests that change process-wide state (environment variables or the loaded OASIS DNA) run one at a time.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class ProcessStateCollection
    {
        public const string Name = "WEB7 process-wide state";
    }

    /// <summary>The shipping host, booted from the same test DNA as every other test in this assembly.</summary>
    public sealed class Web7TestDnaFactory : WebApplicationFactory<Program>
    {
        public Web7TestDnaFactory() => TestHost.UseTestDna();
    }

    /// <summary>
    /// The shared API key gate in the shipping WEB7 pipeline (the WEB7 OASIS Symbiotic Layer API): the deploy health check and Swagger answer
    /// without the key, and every other route needs it.
    /// </summary>
    [Collection(ProcessStateCollection.Name)]
    public sealed class Web7ApiKeyGateHostTests : ApiKeyGateHostTests, IClassFixture<Web7TestDnaFactory>
    {
        public Web7ApiKeyGateHostTests(Web7TestDnaFactory factory) : base(factory.Server) { }

        protected override string DeployHost => "web7";

        protected override string ProtectedPath => "/v1/symbiosis/sessions/00000000-0000-0000-0000-000000000000";

        protected override IEnumerable<(HttpMethod Method, string Path)> KeylessRequests => new[]
        {
            (HttpMethod.Get, "/health"),
            (HttpMethod.Get, "/swagger/index.html"),
        };
    }
}

using Microsoft.AspNetCore.Mvc.Testing;
using NextGenSoftware.OASIS.API.HostMiddleware.TestSupport;
using Xunit;

namespace NextGenSoftware.OASIS.Web10.WebAPI.IntegrationTests
{
    /// <summary>Tests that change process-wide state (environment variables or the loaded OASIS DNA) run one at a time.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class ProcessStateCollection
    {
        public const string Name = "WEB10 process-wide state";
    }

    /// <summary>The shipping host, booted from the same test DNA as every other test in this assembly.</summary>
    public sealed class Web10TestDnaFactory : WebApplicationFactory<Program>
    {
        public Web10TestDnaFactory() => TestHost.UseTestDna();
    }

    /// <summary>
    /// The shared API key gate in the shipping WEB10 pipeline (the WEB10 OASIS Source Layer API): the deploy health check and Swagger answer
    /// without the key, and every other route needs it.
    /// </summary>
    [Collection(ProcessStateCollection.Name)]
    public sealed class Web10ApiKeyGateHostTests : ApiKeyGateHostTests, IClassFixture<Web10TestDnaFactory>
    {
        public Web10ApiKeyGateHostTests(Web10TestDnaFactory factory) : base(factory.Server) { }

        protected override string DeployHost => "web10";

        protected override string ProtectedPath => "/v1/source";

        protected override IEnumerable<(HttpMethod Method, string Path)> KeylessRequests => new[]
        {
            (HttpMethod.Get, "/health"),
            (HttpMethod.Get, "/swagger/index.html"),
        };
    }
}

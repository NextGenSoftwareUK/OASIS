using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura.TestHarness
{
    class Program
    {
        // OASIS_AURA_URI, OASIS_AURA_USERNAME (default neo4j) and OASIS_AURA_PASSWORD name an Aura instance, or any Neo4j (a local
        // container in CI). The harness runs one real avatar and holon save and load round trip and prints PASS or FAIL per step.
        static async Task Main(string[] args)
        {
            Console.WriteLine("NEXTGEN SOFTWARE Neo4jOASIS (Aura) TEST HARNESS");
            var provider = new Neo4jOASIS(
                Environment.GetEnvironmentVariable("OASIS_AURA_URI") ?? throw new InvalidOperationException("Set OASIS_AURA_URI to your Aura bolt URI."),
                Environment.GetEnvironmentVariable("OASIS_AURA_USERNAME") ?? "neo4j",
                Environment.GetEnvironmentVariable("OASIS_AURA_PASSWORD") ?? throw new InvalidOperationException("Set OASIS_AURA_PASSWORD."));
            await LocalChainRoundTrip.RoundTripAsync(provider);
        }
    }
}

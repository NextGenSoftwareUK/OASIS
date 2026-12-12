using System;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.TestHarness
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("NEXTGEN SOFTWARE Neo4jOASIS TEST HARNESS");

            var uri = Environment.GetEnvironmentVariable("NEO4JOASIS_URI") ?? "bolt://localhost:7687";
            var user = Environment.GetEnvironmentVariable("NEO4JOASIS_USERNAME") ?? "neo4j";
            var password = Environment.GetEnvironmentVariable("NEO4JOASIS_PASSWORD");
            if (string.IsNullOrEmpty(password))
            {
                Console.WriteLine("Set NEO4JOASIS_PASSWORD (and NEO4JOASIS_URI, NEO4JOASIS_USERNAME) and try again.");
                return;
            }

            await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(new Neo4jOASIS(uri, user, password));
        }
    }
}

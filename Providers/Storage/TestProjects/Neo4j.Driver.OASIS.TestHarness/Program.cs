using System;
using System.Threading.Tasks;
using Neo4j.Driver;

namespace Neo4j.Driver.OASIS.TestHarness
{
    public static class Program
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

        private static void Check(string step, bool passed)
        {
            if (!passed) throw new InvalidOperationException("FAIL " + step);
            Console.WriteLine("PASS " + step);
        }

        public static async Task<int> Main()
        {
            var driver = GraphDatabase.Driver(Required("NEO4JOASIS_URI"),
                AuthTokens.Basic(Required("NEO4JOASIS_USERNAME"), Required("NEO4JOASIS_PASSWORD")));
            try
            {
                await driver.VerifyConnectivityAsync();
                Check("connect", true);
                var session = driver.AsyncSession();
                try
                {
                    var cursor = await session.RunAsync("RETURN $v AS v", new { v = 42L });
                    Check("query", (await cursor.SingleAsync())["v"].As<long>() == 42L);
                }
                finally { await session.CloseAsync(); }
            }
            finally { await driver.CloseAsync(); }
            return 0;
        }
    }
}

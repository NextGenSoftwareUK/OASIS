using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS.IntegrationTests
{
    /// <summary>Round trip against a real 0-db (zdb) server built from the official source by the CI job
    /// (OASIS_ZDB_HOST / OASIS_ZDB_PORT, loopback). Fails in CI when the fixture is missing.</summary>
    public class ZdbKeyValueBackendTests
    {
        private static ZdbKeyValueBackend Backend()
        {
            var host = Environment.GetEnvironmentVariable("OASIS_ZDB_HOST");
            if (string.IsNullOrWhiteSpace(host))
            {
                Assert.True(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true", "The CI job must start zdb.");
                return null;
            }
            Assert.True(host == "127.0.0.1" || host == "localhost");
            return new ZdbKeyValueBackend(host, int.Parse(Environment.GetEnvironmentVariable("OASIS_ZDB_PORT") ?? "9900"));
        }

        [Fact]
        public async Task PutGetListDeleteRoundTrip()
        {
            using var zdb = Backend();
            if (zdb == null) return;
            await zdb.VerifyAsync();
            var prefix = "oasis/test/" + Guid.NewGuid().ToString("N") + "/";
            await zdb.PutAsync(prefix + "a", "{\"name\":\"alpha\"}");
            await zdb.PutAsync(prefix + "b", "{\"name\":\"beta\"}");
            Assert.Equal("{\"name\":\"alpha\"}", await zdb.GetAsync(prefix + "a"));
            var keys = await zdb.ListKeysAsync(prefix);
            Assert.Equal(new[] { prefix + "a", prefix + "b" }, keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            await zdb.DeleteAsync(prefix + "a");
            Assert.Null(await zdb.GetAsync(prefix + "a"));
            await zdb.DeleteAsync(prefix + "missing");
        }
    }
}

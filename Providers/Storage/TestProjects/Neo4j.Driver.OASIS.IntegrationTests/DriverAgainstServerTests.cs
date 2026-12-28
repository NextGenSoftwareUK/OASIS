using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading.Tasks;
using Neo4j.Driver;

namespace Neo4j.Driver.OASIS.IntegrationTests
{
    [TestClass]
    public class DriverAgainstServerTests
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

        private static IDriver Driver(string password)
            => GraphDatabase.Driver(Required("NEO4JOASIS_URI"), AuthTokens.Basic(Required("NEO4JOASIS_USERNAME"), password));

        [TestMethod]
        public async Task ParameterisedQuery_RoundTripsThroughTheServer()
        {
            await using var driver = new Owned(Driver(Required("NEO4JOASIS_PASSWORD")));
            var session = driver.Value.AsyncSession();
            try
            {
                var cursor = await session.RunAsync("RETURN $v AS v", new { v = 42L });
                var record = await cursor.SingleAsync();
                Assert.AreEqual(42L, record["v"].As<long>());
            }
            finally { await session.CloseAsync(); }
        }

        [TestMethod]
        public async Task WrongPassword_IsRefused()
        {
            await using var driver = new Owned(Driver("not-the-password-" + Guid.NewGuid().ToString("N")));
            await Assert.ThrowsExceptionAsync<AuthenticationException>(() => driver.Value.VerifyConnectivityAsync());
        }

        private sealed class Owned : IAsyncDisposable
        {
            public Owned(IDriver value) => Value = value;
            public IDriver Value { get; }
            public async ValueTask DisposeAsync() => await Value.CloseAsync();
        }
    }
}

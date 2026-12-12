using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.NileOASIS.UnitTests
{
    /// <summary>
    /// NileOASIS construction contract and identity, with no database contacted (the Postgres wire behaviour is covered by
    /// the real-engine integration tests and harness in CI). Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class NileOASISContractTests
    {
        private const string Connection = "Host=127.0.0.1;Port=1;Database=x;Username=u;Password=p;Timeout=1";

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("   ")]
        public void Constructor_RequiresAConnectionString(string connection) =>
            Assert.ThrowsException<ArgumentException>(() => new NileOASIS(connection));

        [TestMethod]
        public void Provider_DescribesItselfAsANileStorageProvider()
        {
            var provider = new NileOASIS(Connection);
            Assert.AreEqual("NileOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.NileOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Storage, provider.ProviderCategory.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task Dispose_IsIdempotentAndTheProviderStaysDeactivated()
        {
            var provider = new NileOASIS(Connection);
            provider.Dispose();
            provider.Dispose();
            await provider.DisposeAsync();
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}

using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.UnitTests
{
    /// <summary>
    /// FlyIOOASIS construction contract and identity, with no database contacted (the Postgres wire behaviour is covered by
    /// the real-engine integration tests and harness in CI). Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class FlyIOOASISContractTests
    {
        private const string Connection = "Host=127.0.0.1;Port=1;Database=x;Username=u;Password=p;Timeout=1";

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("   ")]
        public void Constructor_RequiresAConnectionString(string connection) =>
            Assert.ThrowsException<ArgumentException>(() => new FlyIOOASIS(connection));

        [TestMethod]
        public void Provider_DescribesItselfAsAFlyIOStorageProvider()
        {
            var provider = new FlyIOOASIS(Connection);
            Assert.AreEqual("FlyIOOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.FlyIOOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Storage, provider.ProviderCategory.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public void OwnedSandboxSource_IsAFlyProviderBoundToTheOwnedDatabase()
        {
            var source = FlyIOOASIS.ForOwnedSandboxQueries("secret");
            Assert.AreEqual(ProviderType.FlyIOOASIS, source.ProviderType.Value);
            Assert.IsInstanceOfType(source, typeof(NextGenSoftware.OASIS.API.Core.Interfaces.ICosmicReadOnlyQueryActivation));
        }
    }
}

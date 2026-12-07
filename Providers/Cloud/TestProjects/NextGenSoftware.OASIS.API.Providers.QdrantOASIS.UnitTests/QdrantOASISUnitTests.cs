using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.QdrantOASIS;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS.UnitTests
{
    [TestClass]
    public class QdrantOASISProviderTests
    {
        private QdrantOASIS _provider;

        [TestInitialize]
        public void Setup()
        {
            _provider = new QdrantOASIS("http://localhost:6333");
        }

        [TestMethod]
        public void ProviderType_ShouldBeQdrantOASIS()
        {
            Assert.AreEqual(ProviderType.QdrantOASIS, _provider.ProviderType.Value);
        }

        [TestMethod]
        public void IsProviderActivated_ShouldBeFalseInitially()
        {
            Assert.IsFalse(_provider.IsProviderActivated);
        }

        [TestMethod]
        public void ProviderName_ShouldBeQdrantOASIS()
        {
            Assert.AreEqual("QdrantOASIS", _provider.ProviderName);
        }

        [TestMethod]
        public void ProviderDescription_ShouldNotBeEmpty()
        {
            Assert.IsNotNull(_provider.ProviderDescription);
            Assert.IsFalse(string.IsNullOrEmpty(_provider.ProviderDescription));
        }


        [TestCleanup]
        public void Cleanup()
        {
            if (_provider != null && _provider.IsProviderActivated)
                _provider.DeActivateProvider();
        }
    }
}

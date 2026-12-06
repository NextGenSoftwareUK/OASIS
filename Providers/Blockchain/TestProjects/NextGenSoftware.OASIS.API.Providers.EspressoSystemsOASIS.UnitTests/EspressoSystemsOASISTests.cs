using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS.UnitTests
{
    [TestClass]
    public class EspressoSystemsOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_DeclaresEspressoProvider()
        {
            var provider = new EspressoSystemsOASIS();
            Assert.AreEqual("EspressoSystemsOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.EspressoSystemsOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task Activate_UnreachableQueryService_FailsAndStaysInactive()
        {
            var provider = new EspressoSystemsOASIS(Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "Espresso activation failed");
        }

        [TestMethod]
        public async Task LoadBlockAndTransaction_UnreachableQueryService_AreErrors()
        {
            var provider = new EspressoSystemsOASIS(Unreachable);
            var block = await provider.LoadHolonAsync("100");
            Assert.IsTrue(block.IsError);
            Assert.IsNull(block.Result);
            var tx = await provider.LoadHolonAsync("0xabc");
            Assert.IsTrue(tx.IsError);
        }

        [TestMethod]
        public async Task LoadAllHolons_UnreachableQueryService_IsError()
        {
            var result = await new EspressoSystemsOASIS(Unreachable).LoadAllHolonsAsync();
            Assert.IsTrue(result.IsError);
        }

        [TestMethod]
        public async Task Search_UnreachableQueryService_IsErrorNotEmptySuccess()
        {
            var result = await new EspressoSystemsOASIS(Unreachable).SearchAsync(
                new SearchParams { FilterByMetaData = new Dictionary<string, string> { ["query"] = "100" } });
            Assert.IsTrue(result.IsError);
        }

        [TestMethod]
        public async Task MetadataSearch_UnsupportedKeysAndUnreachableBlocks_AreErrors()
        {
            var provider = new EspressoSystemsOASIS(Unreachable);
            var unsupported = await provider.LoadHolonsByMetaDataAsync("owner", "x");
            Assert.IsTrue(unsupported.IsError);
            StringAssert.Contains(unsupported.Message, "Supported: block, blockHeight");
            var multi = await provider.LoadHolonsByMetaDataAsync(new Dictionary<string, string> { ["owner"] = "x", ["block"] = "5" }, MetaKeyValuePairMatchMode.Any);
            Assert.IsTrue(multi.IsError);
            var none = await provider.LoadHolonsByMetaDataAsync(new Dictionary<string, string>(), MetaKeyValuePairMatchMode.Any);
            Assert.IsTrue(none.IsError);
        }

        [TestMethod]
        public async Task Writes_AreRefusedAsReadOnly()
        {
            var provider = new EspressoSystemsOASIS(Unreachable);
            Assert.IsTrue((await provider.SaveHolonAsync(new Holon())).IsError);
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            var delete = await provider.DeleteHolonAsync(Guid.NewGuid());
            Assert.IsTrue(delete.IsError);
            StringAssert.Contains(delete.Message, "immutable");
        }

        [TestMethod]
        public void PublicHeaderSource_ValidatesConfiguration()
        {
            var owner = Guid.NewGuid();
            Assert.ThrowsException<ArgumentException>(() => EspressoPublicBlockHeaderSource.FromJson($"{{\"schema\":1,\"heights\":[1],\"sourceOwner\":\"{owner}\",\"extra\":1}}"));
            Assert.ThrowsException<ArgumentException>(() => new EspressoPublicBlockHeaderSource(new uint[] { 3, 3 }, owner));
            Assert.ThrowsException<ArgumentException>(() => new EspressoPublicBlockHeaderSource(new uint[] { 3 }, Guid.Empty));
            using var source = EspressoPublicBlockHeaderSource.FromJson($"{{\"schema\":1,\"heights\":[10,20],\"sourceOwner\":\"{owner}\"}}");
            Assert.AreEqual(ProviderType.EspressoSystemsOASIS, source.QueryProviderType);
        }

        [TestMethod]
        public async Task PublicHeaderSource_QueryWithoutPlan_IsRefused()
        {
            using var source = new EspressoPublicBlockHeaderSource(new uint[] { 10 }, Guid.NewGuid());
            var result = await source.ExecuteCosmicQueryAsync<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>(null, 10, CancellationToken.None);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", result.ErrorCode);
        }
    }
}

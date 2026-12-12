using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS;

namespace NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS.UnitTests
{
    [TestClass]
    public class GelatoNetworkOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_DeclaresGelatoProvider()
        {
            var provider = new GelatoNetworkOASIS();
            Assert.AreEqual("GelatoNetworkOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.GelatoNetworkOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task Activate_UnreachableRelay_FailsAndStaysInactive()
        {
            var provider = new GelatoNetworkOASIS("", Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "Gelato activation failed");
        }

        [TestMethod]
        public async Task SaveHolon_WithoutSponsorKey_IsError()
        {
            var result = await new GelatoNetworkOASIS("", Unreachable).SaveHolonAsync(new Holon());
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "sponsorApiKey");
        }

        [TestMethod]
        public async Task SaveHolon_WithSponsorKeyUnreachableRelay_IsError()
        {
            var holon = new Holon();
            holon.MetaData["target"] = "0x1111111111111111111111111111111111111111";
            var result = await new GelatoNetworkOASIS("test-key", Unreachable).SaveHolonAsync(holon);
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "relay submit");
        }

        [TestMethod]
        public async Task SaveHolons_ContinueOnError_StillReportsFailures()
        {
            var result = await new GelatoNetworkOASIS("", Unreachable).SaveHolonsAsync(new IHolon[] { new Holon(), new Holon() }, coe: true);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual(0, result.Result.Count());
            StringAssert.Contains(result.Message, "2 Gelato relay submission(s) failed");
        }

        [TestMethod]
        public async Task LoadTask_UnreachableRelay_IsError()
        {
            var result = await new GelatoNetworkOASIS("", Unreachable).LoadHolonAsync("0xtask");
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
        }

        [TestMethod]
        public async Task Search_UnreachableRelay_IsErrorNotEmptySuccess()
        {
            var result = await new GelatoNetworkOASIS("", Unreachable).SearchAsync(
                new SearchParams { FilterByMetaData = new Dictionary<string, string> { ["query"] = "0xtask" } });
            Assert.IsTrue(result.IsError);
        }

        [TestMethod]
        public async Task MetadataSearch_UnsupportedKeys_AreErrors()
        {
            var provider = new GelatoNetworkOASIS("", Unreachable);
            var single = await provider.LoadHolonsByMetaDataAsync("owner", "x");
            Assert.IsTrue(single.IsError);
            StringAssert.Contains(single.Message, "Supported: task_id, taskId");
            var multi = await provider.LoadHolonsByMetaDataAsync(new Dictionary<string, string> { ["owner"] = "x" }, MetaKeyValuePairMatchMode.All);
            Assert.IsTrue(multi.IsError);
        }

        [TestMethod]
        public async Task UnsupportedOperations_AreErrors()
        {
            var provider = new GelatoNetworkOASIS("", Unreachable);
            Assert.IsTrue((await provider.LoadAllHolonsAsync()).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync("t")).IsError);
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await provider.ExportAllAsync()).IsError);
        }
    }
}

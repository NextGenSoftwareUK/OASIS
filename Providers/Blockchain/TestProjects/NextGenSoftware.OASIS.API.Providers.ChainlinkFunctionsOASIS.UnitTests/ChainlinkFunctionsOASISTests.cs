using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS.UnitTests
{
    [TestClass]
    public class ChainlinkFunctionsOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_DefaultsToMainnetRouter()
        {
            var provider = new ChainlinkFunctionsOASIS();
            Assert.AreEqual("ChainlinkFunctionsOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.ChainlinkFunctionsOASIS, provider.ProviderType.Value);
            Assert.AreEqual(42, ChainlinkFunctionsOASIS.MainnetRouter.Length);
        }

        [TestMethod]
        public void Constructor_RejectsMissingRpcAndMalformedRouter()
        {
            Assert.ThrowsException<ArgumentException>(() => new ChainlinkFunctionsOASIS(""));
            Assert.ThrowsException<ArgumentException>(() => new ChainlinkFunctionsOASIS(Unreachable, "0x1234"));
            Assert.ThrowsException<ArgumentException>(() => new ChainlinkFunctionsOASIS(Unreachable, "65Dcc24F8ff9e51F10DCc7Ed1e4e2A61e6E14bd6aa"));
        }

        [TestMethod]
        public async Task Activate_UnreachableRpc_FailsAndStaysInactive()
        {
            var provider = new ChainlinkFunctionsOASIS(Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "activation failed");
        }

        [TestMethod]
        public async Task LoadAvatarByProviderKey_NonNumericOrZeroSubscription_IsError()
        {
            var provider = new ChainlinkFunctionsOASIS(Unreachable);
            var bad = await provider.LoadAvatarByProviderKeyAsync("abc");
            Assert.IsTrue(bad.IsError);
            StringAssert.Contains(bad.Message, "positive integer");
            var zero = await provider.LoadAvatarByProviderKeyAsync("0");
            Assert.IsTrue(zero.IsError);
            StringAssert.Contains(zero.Message, "positive integer");
        }

        [TestMethod]
        public async Task LoadAvatarByProviderKey_ValidIdUnreachableRpc_IsError()
        {
            var result = await new ChainlinkFunctionsOASIS(Unreachable).LoadAvatarByProviderKeyAsync("1");
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
        }

        [TestMethod]
        public async Task GetSubscriptionCount_UnreachableRpc_IsError()
        {
            var result = await new ChainlinkFunctionsOASIS(Unreachable).GetSubscriptionCountAsync();
            Assert.IsTrue(result.IsError);
        }

        [TestMethod]
        public async Task Writes_AreRefusedAsReadOnly()
        {
            var provider = new ChainlinkFunctionsOASIS(Unreachable);
            var save = await provider.SaveHolonAsync(new Holon { Name = "x" });
            Assert.IsTrue(save.IsError);
            StringAssert.Contains(save.Message, "read-only");
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.ImportAsync(new List<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>())).IsError);
        }

        [TestMethod]
        public async Task RequestReads_AreRefusedBecauseRequestsAreEvents()
        {
            var provider = new ChainlinkFunctionsOASIS(Unreachable);
            var holon = await provider.LoadHolonAsync("req-1");
            Assert.IsTrue(holon.IsError);
            StringAssert.Contains(holon.Message, "Functions Router events");
            Assert.IsTrue((await provider.LoadAllHolonsAsync()).IsError);
            Assert.IsTrue((await provider.LoadAvatarAsync(Guid.NewGuid())).IsError);
        }

        [TestMethod]
        public async Task Search_WithoutQuery_IsError()
        {
            var result = await new ChainlinkFunctionsOASIS(Unreachable).SearchAsync(new SearchParams { FilterByMetaData = new Dictionary<string, string>() });
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "subscription id");
        }
    }
}

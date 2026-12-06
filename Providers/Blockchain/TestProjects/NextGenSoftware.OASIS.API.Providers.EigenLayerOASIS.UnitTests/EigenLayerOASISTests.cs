using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.UnitTests
{
    [TestClass]
    public class EigenLayerOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1";
        private const string Address = "0x1111111111111111111111111111111111111111";

        [TestMethod]
        public void Constructor_DeclaresEigenLayerProvider()
        {
            var provider = new EigenLayerOASIS();
            Assert.AreEqual("EigenLayerOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.EigenLayerOASIS, provider.ProviderType.Value);
        }

        [TestMethod]
        public void Constructor_RejectsMissingRpcAndNonHexDelegationManager()
        {
            Assert.ThrowsException<ArgumentException>(() => new EigenLayerOASIS(" "));
            Assert.ThrowsException<ArgumentException>(() => new EigenLayerOASIS(Unreachable, "0xZZ53d51b77dc0d36036fc1fcc8cb819df8ef37a"));
            Assert.ThrowsException<ArgumentException>(() => new EigenLayerOASIS(Unreachable, "0x39053d"));
        }

        [TestMethod]
        public async Task Activate_UnreachableRpc_FailsAndStaysInactive()
        {
            var provider = new EigenLayerOASIS(Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "activation failed");
        }

        [TestMethod]
        public async Task LoadAvatar_InvalidAddress_IsErrorBeforeAnyCall()
        {
            var result = await new EigenLayerOASIS(Unreachable).LoadAvatarByProviderKeyAsync("not-an-address");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "20-byte Ethereum address");
        }

        [TestMethod]
        public async Task LoadOperatorHolon_ValidAddressUnreachableRpc_IsError()
        {
            var result = await new EigenLayerOASIS(Unreachable).LoadHolonAsync(Address);
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
        }

        [TestMethod]
        public async Task Writes_AreRefusedAsReadOnly_AndListsNeedAnIndexer()
        {
            var provider = new EigenLayerOASIS(Unreachable);
            var save = await provider.SaveHolonAsync(new Holon());
            Assert.IsTrue(save.IsError);
            StringAssert.Contains(save.Message, "read-only");
            Assert.IsTrue((await provider.DeleteAvatarAsync(Guid.NewGuid())).IsError);
            var all = await provider.LoadAllAvatarsAsync();
            Assert.IsTrue(all.IsError);
            StringAssert.Contains(all.Message, "event indexer");
        }

        [TestMethod]
        public async Task Search_WithoutQuery_IsError()
        {
            var result = await new EigenLayerOASIS(Unreachable).SearchAsync(new SearchParams { FilterByMetaData = new Dictionary<string, string>() });
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "Ethereum address");
        }

        [TestMethod]
        public async Task GuidAndEmailLookups_AreUnsupported_AndDetailValidatesAddress()
        {
            var provider = new EigenLayerOASIS(Unreachable);
            Assert.IsTrue((await provider.LoadHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
            var detail = await provider.LoadAvatarDetailByUsernameAsync("0x123");
            Assert.IsTrue(detail.IsError);
            StringAssert.Contains(detail.Message, "20-byte Ethereum address");
        }
    }
}

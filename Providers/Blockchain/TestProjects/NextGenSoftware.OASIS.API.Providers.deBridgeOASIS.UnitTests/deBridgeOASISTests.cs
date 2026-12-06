using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.deBridgeOASIS;

namespace NextGenSoftware.OASIS.API.Providers.deBridgeOASIS.UnitTests
{
    [TestClass]
    public class deBridgeOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_DeclaresDeBridgeNetworkProvider()
        {
            var provider = new deBridgeOASIS();
            Assert.AreEqual("deBridgeOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.deBridgeOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public void ChainName_MapsKnownDeBridgeIdsAndLabelsUnknownOnes()
        {
            Assert.AreEqual("ethereum", deBridgeOASIS.ChainName("1"));
            Assert.AreEqual("arbitrum", deBridgeOASIS.ChainName("42161"));
            Assert.AreEqual("solana", deBridgeOASIS.ChainName("7565164"));
            Assert.AreEqual("debridge-chain-999", deBridgeOASIS.ChainName("999"));
            Assert.IsNull(deBridgeOASIS.ChainName(null));
        }

        [TestMethod]
        public async Task Activate_UnreachableStatsApi_FailsAndStaysInactive()
        {
            var provider = new deBridgeOASIS(Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "api/Orders/filteredList");
        }

        [TestMethod]
        public async Task BlankHashAndAddress_AreErrors()
        {
            var provider = new deBridgeOASIS(Unreachable);
            var byTx = await provider.GetTransfersBySourceTxAsync(" ");
            Assert.IsTrue(byTx.IsError);
            StringAssert.Contains(byTx.Message, "source transaction hash is required");
            var byAddress = await provider.GetTransfersByAddressAsync(null);
            Assert.IsTrue(byAddress.IsError);
            StringAssert.Contains(byAddress.Message, "address is required");
        }

        [TestMethod]
        public async Task GetOrder_UnreachableStatsApi_IsError()
        {
            var result = await new deBridgeOASIS(Unreachable).GetOrderAsync("0x1234");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "api/Orders/0x1234");
        }

        [TestMethod]
        public async Task GetTransfersBySourceTx_UnreachableStatsApi_IsError()
        {
            var result = await new deBridgeOASIS(Unreachable).GetTransfersBySourceTxAsync("0xfeed");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "api/Transaction/0xfeed/orderIds");
        }

        [TestMethod]
        public void PublicOrderSource_RejectsNonCanonicalIdsAndEmptyOwner()
        {
            using var handler = new HttpClientHandler();
            var valid = "0x" + new string('a', 64);
            Assert.ThrowsException<ArgumentException>(() => new DeBridgePublicOrderMetadataSource(handler, new[] { "0xABC" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new DeBridgePublicOrderMetadataSource(handler, new[] { "0x" + new string('A', 64) }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new DeBridgePublicOrderMetadataSource(handler, new[] { valid, valid }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new DeBridgePublicOrderMetadataSource(handler, new[] { valid }, Guid.Empty));
        }

        [TestMethod]
        public void PublicOrderSource_FromJson_RejectsUnknownSchema()
        {
            Assert.ThrowsException<ArgumentException>(() => DeBridgePublicOrderMetadataSource.FromJson("{\"schema\":1,\"apiKey\":\"x\"}"));
        }
    }
}

using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.WormholeOASIS;
using Provider = NextGenSoftware.OASIS.API.Providers.WormholeOASIS.WormholeOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.WormholeOASIS.UnitTests
{
    [TestClass]
    public class WormholeOASISTests
    {
        private const string Loopback = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_SetsProviderIdentity()
        {
            var p = new Provider(Loopback);
            Assert.AreEqual("WormholeOASIS", p.ProviderName);
            Assert.AreEqual(PT.WormholeOASIS, p.ProviderType.Value);
        }

        [TestMethod]
        public void ChainName_MapsKnownWormholeChainIds()
        {
            Assert.AreEqual("solana", Provider.ChainName(1));
            Assert.AreEqual("ethereum", Provider.ChainName(2));
            Assert.AreEqual("base", Provider.ChainName(30));
        }

        [TestMethod]
        public void ChainName_UnknownId_IsQualifiedNotGuessed()
        {
            Assert.AreEqual("wormhole-chain-9999", Provider.ChainName(9999));
        }

        [TestMethod]
        public async Task Lookups_RequireHashAndAddress()
        {
            var p = new Provider(Loopback);
            var byTx = await p.GetTransfersBySourceTxAsync("");
            Assert.IsTrue(byTx.IsError);
            StringAssert.Contains(byTx.Message, "source transaction hash is required");
            var byAddr = await p.GetTransfersByAddressAsync(null);
            Assert.IsTrue(byAddr.IsError);
            StringAssert.Contains(byAddr.Message, "address is required");
        }

        [TestMethod]
        public async Task Lookups_AgainstUnreachableApi_AreErrors()
        {
            var p = new Provider(Loopback);
            Assert.IsTrue((await p.GetTransfersBySourceTxAsync("0x" + new string('b', 64))).IsError);
            Assert.IsTrue((await p.GetTransferAsync(2, new string('0', 64), "1")).IsError);
        }

        [TestMethod]
        public async Task Activate_AgainstUnreachableApi_IsErrorAndNotActivated()
        {
            var p = new Provider(Loopback);
            Assert.IsTrue((await p.ActivateProviderAsync()).IsError);
            Assert.IsFalse(p.IsProviderActivated);
        }

        [TestMethod]
        public void MetadataSource_FromJson_RejectsSignerFieldsAndNull()
        {
            Assert.ThrowsException<ArgumentException>(() => WormholePublicOperationMetadataSource.FromJson(null));
            var json = "{\"schema\":1,\"apiUrl\":\"https://api.wormholescan.io\",\"messages\":{},\"sourceOwner\":\"" + Guid.NewGuid() + "\"}";
            Assert.ThrowsException<ArgumentException>(() => WormholePublicOperationMetadataSource.FromJson(json));
        }
    }
}

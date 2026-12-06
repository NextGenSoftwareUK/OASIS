using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.SynapseOASIS;
using Provider = NextGenSoftware.OASIS.API.Providers.SynapseOASIS.SynapseOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.SynapseOASIS.UnitTests
{
    [TestClass]
    public class SynapseOASISTests
    {
        private const string Loopback = "http://127.0.0.1:1";
        private static readonly string TxId = "0x" + new string('a', 64);

        [TestMethod]
        public void Constructor_SetsProviderIdentity()
        {
            var p = new Provider(Loopback);
            Assert.AreEqual("SynapseOASIS", p.ProviderName);
            Assert.AreEqual(PT.SynapseOASIS, p.ProviderType.Value);
        }

        [TestMethod]
        public async Task GetTransfersBySourceTx_EmptyHash_IsRefused()
        {
            var r = await new Provider(Loopback).GetTransfersBySourceTxAsync(" ");
            Assert.IsTrue(r.IsError);
            StringAssert.Contains(r.Message, "source transaction hash is required");
        }

        [TestMethod]
        public async Task GetTransfersByAddress_IsUnsupportedByTheApi()
        {
            var r = await new Provider(Loopback).GetTransfersByAddressAsync("0x0000000000000000000000000000000000000001");
            Assert.IsTrue(r.IsError);
            StringAssert.Contains(r.Message, "no transfer lookup by address");
        }

        [TestMethod]
        public async Task Lookups_AgainstUnreachableApi_AreErrors()
        {
            var p = new Provider(Loopback);
            Assert.IsTrue((await p.GetTransfersBySourceTxAsync(TxId)).IsError);
            Assert.IsTrue((await p.GetBridgeQuotesAsync(1, "0xa0b8", "1000000", 42161, "0xaf88")).IsError);
        }

        [TestMethod]
        public async Task Activate_AgainstUnreachableApi_IsErrorAndNotActivated()
        {
            var p = new Provider(Loopback);
            Assert.IsTrue((await p.ActivateProviderAsync()).IsError);
            Assert.IsFalse(p.IsProviderActivated);
        }

        [TestMethod]
        public void MetadataSource_FromJson_RejectsExtraFields()
        {
            var json = "{\"schema\":1,\"messageIds\":[\"" + TxId + "\"],\"sourceOwner\":\"" + Guid.NewGuid() + "\",\"privateKey\":\"x\"}";
            Assert.ThrowsException<ArgumentException>(() => SynapsePublicTransactionMetadataSource.FromJson(json));
        }

        [TestMethod]
        public void MetadataSource_RejectsNonCanonicalIdsAndEmptyOwner()
        {
            using var handler = new HttpClientHandler();
            Assert.ThrowsException<ArgumentException>(() => new SynapsePublicTransactionMetadataSource(handler, new[] { "0xABC" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new SynapsePublicTransactionMetadataSource(handler, new[] { TxId }, Guid.Empty));
            Assert.ThrowsException<ArgumentException>(() => new SynapsePublicTransactionMetadataSource(handler, new[] { TxId, TxId }, Guid.NewGuid()));
        }

        [TestMethod]
        public void MetadataSource_AcceptsCanonicalIdsAndIsInactiveUntilActivated()
        {
            using var source = new SynapsePublicTransactionMetadataSource(new HttpClientHandler(), new[] { TxId }, Guid.NewGuid(), ownsHandler: true);
            Assert.AreEqual(PT.SynapseOASIS, source.QueryProviderType);
            Assert.IsFalse(source.IsProviderActivated);
        }
    }
}

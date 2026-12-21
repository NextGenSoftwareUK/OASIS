using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS;

namespace NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS.UnitTests
{
    [TestClass]
    public class LayerZeroV2OASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1/v1";
        private static readonly string MessageId = "0x" + new string('a', 64);

        [TestMethod]
        public void Constructor_DeclaresLayerZeroNetworkProvider()
        {
            var provider = new LayerZeroV2OASIS();
            Assert.AreEqual("LayerZeroV2OASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.LayerZeroV2OASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Activate_UnreachableScan_FailsAndStaysInactive()
        {
            var provider = new LayerZeroV2OASIS(Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "messages/latest?limit=1");
        }

        [TestMethod]
        public async Task BlankHashAndAddress_AreErrors()
        {
            var provider = new LayerZeroV2OASIS(Unreachable);
            var byTx = await provider.GetTransfersBySourceTxAsync("");
            Assert.IsTrue(byTx.IsError);
            StringAssert.Contains(byTx.Message, "source transaction hash is required");
            var byAddress = await provider.GetTransfersByAddressAsync(" ");
            Assert.IsTrue(byAddress.IsError);
            StringAssert.Contains(byAddress.Message, "address is required");
        }

        [TestMethod]
        public async Task GetTransfersByAddress_ClampsLimitInRequestPath()
        {
            var result = await new LayerZeroV2OASIS(Unreachable).GetTransfersByAddressAsync("0xabc", 5000);
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "messages/wallet/0xabc?limit=100");
        }

        [TestMethod]
        public async Task GetTransferByGuid_UnreachableScan_IsError()
        {
            var result = await new LayerZeroV2OASIS(Unreachable).GetTransferByGuidAsync(MessageId);
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
        }

        [TestMethod]
        public void PublicMessageSource_RejectsBadIdsOwnerAndSchema()
        {
            using var client = new HttpClient();
            Assert.ThrowsException<ArgumentException>(() => LayerZeroPublicMessageMetadataSource.FromJson(
                $"{{\"schema\":1,\"messageIds\":[\"{MessageId}\"],\"sourceOwner\":\"{Guid.NewGuid()}\",\"apiKey\":\"x\"}}"));
            Assert.ThrowsException<ArgumentException>(() => new LayerZeroPublicMessageMetadataSource(client, new[] { MessageId.ToUpperInvariant() }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new LayerZeroPublicMessageMetadataSource(client, new[] { MessageId }, Guid.Empty));
        }

        [TestMethod]
        public async Task PublicMessageSource_FromJson_ValidConfigRefusesPlanlessQuery()
        {
            using var source = LayerZeroPublicMessageMetadataSource.FromJson(
                $"{{\"schema\":1,\"messageIds\":[\"{MessageId}\"],\"sourceOwner\":\"{Guid.NewGuid()}\"}}");
            Assert.AreEqual(ProviderType.LayerZeroV2OASIS, source.QueryProviderType);
            var result = await source.ExecuteCosmicQueryAsync<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>(null, 10, CancellationToken.None);
            Assert.IsTrue(result.IsError);
        }
    }
}

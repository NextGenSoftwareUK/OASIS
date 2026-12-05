using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.HyperlaneOASIS;

namespace NextGenSoftware.OASIS.API.Providers.HyperlaneOASIS.UnitTests
{
    [TestClass]
    public class HyperlaneOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1/v1/graphql";

        [TestMethod]
        public void Constructor_DeclaresHyperlaneNetworkProvider()
        {
            var provider = new HyperlaneOASIS();
            Assert.AreEqual("HyperlaneOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.HyperlaneOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Activate_UnreachableExplorer_FailsAndStaysInactive()
        {
            var provider = new HyperlaneOASIS(Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "Hyperlane Explorer query failed");
        }

        [TestMethod]
        public async Task OddLengthOrNonHexHash_IsErrorBeforeQuery()
        {
            var provider = new HyperlaneOASIS(Unreachable);
            var odd = await provider.GetTransfersBySourceTxAsync("0xabc");
            Assert.IsTrue(odd.IsError);
            StringAssert.Contains(odd.Message, "is not valid hex");
            var nonHex = await provider.GetTransfersBySourceTxAsync("0xzz");
            Assert.IsTrue(nonHex.IsError);
            StringAssert.Contains(nonHex.Message, "is not valid hex");
        }

        [TestMethod]
        public async Task NonBase58Address_IsErrorBeforeQuery()
        {
            // '0', 'O', 'I' and 'l' are outside the base58 alphabet.
            var result = await new HyperlaneOASIS(Unreachable).GetTransfersByAddressAsync("0OIl");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "neither 0x-hex nor base58");
        }

        [TestMethod]
        public async Task BlankMessageId_IsError()
        {
            var result = await new HyperlaneOASIS(Unreachable).GetTransferByMessageIdAsync(" ");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "hash or address is required");
        }

        [TestMethod]
        public async Task ValidHexAndBase58_ReachQuery_AndUnreachableExplorerIsError()
        {
            var provider = new HyperlaneOASIS(Unreachable);
            var hex = await provider.GetTransfersBySourceTxAsync("0x" + new string('a', 64));
            Assert.IsTrue(hex.IsError);
            StringAssert.Contains(hex.Message, "Hyperlane Explorer query failed");
            var solana = await provider.GetTransfersByAddressAsync("11111111111111111111111111111111");
            Assert.IsTrue(solana.IsError);
            StringAssert.Contains(solana.Message, "Hyperlane Explorer query failed");
        }

        [TestMethod]
        public void PublicMessageSource_RejectsBadConfiguration()
        {
            using var client = new HttpClient();
            Assert.ThrowsException<ArgumentException>(() => HyperlanePublicMessageMetadataSource.FromJson("{\"schema\":1,\"apiKey\":\"x\"}"));
            Assert.ThrowsException<ArgumentException>(() => new HyperlanePublicMessageMetadataSource(client,
                new Uri("https://explorer4.hasura.app/v1/graphql"), new[] { "not-an-id" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new HyperlanePublicMessageMetadataSource(client,
                new Uri("http://127.0.0.1:1/v1/graphql"), new[] { "0x" + new string('a', 64) }, Guid.NewGuid()));
        }
    }
}

using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.ChainflipOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ChainflipOASIS.UnitTests
{
    [TestClass]
    public class ChainflipOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_DeclaresChainflipNetworkProvider()
        {
            var provider = new ChainflipOASIS();
            Assert.AreEqual("ChainflipOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.ChainflipOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Activate_UnreachableHealthcheck_FailsAndStaysInactive()
        {
            var provider = new ChainflipOASIS(Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "healthcheck failed");
        }

        [TestMethod]
        public async Task GetTransfersBySourceTx_BlankId_IsError()
        {
            var result = await new ChainflipOASIS(Unreachable).GetTransfersBySourceTxAsync("");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "swap id is required");
        }

        [TestMethod]
        public async Task GetTransfersBySourceTx_UnreachableApi_IsErrorNotEmptySuccess()
        {
            var result = await new ChainflipOASIS(Unreachable).GetTransfersBySourceTxAsync("12345");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "v2/swaps/12345");
        }

        [TestMethod]
        public async Task GetTransfersByAddress_IsUnsupportedError()
        {
            var result = await new ChainflipOASIS(Unreachable).GetTransfersByAddressAsync("0xabc");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "no lookup by address");
        }

        [TestMethod]
        public async Task GetQuote_UnreachableApi_IsErrorAndEscapesQuery()
        {
            var result = await new ChainflipOASIS(Unreachable).GetQuoteAsync("Ethereum", "ETH", "Bitcoin", "BTC", "1000");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "v2/quote?srcChain=Ethereum&srcAsset=ETH&destChain=Bitcoin&destAsset=BTC&amount=1000");
        }

        [TestMethod]
        public void PublicSwapSource_RejectsNonCanonicalSwapIdsAndInsecureEndpoints()
        {
            using var client = new HttpClient();
            var https = new Uri("https://chainflip-swap.chainflip.io/");
            Assert.ThrowsException<ArgumentException>(() => new ChainflipPublicSwapMetadataSource(client, https, new[] { "0123" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new ChainflipPublicSwapMetadataSource(client, https, new[] { "abc" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new ChainflipPublicSwapMetadataSource(client, https, new[] { "1", "1" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new ChainflipPublicSwapMetadataSource(client, new Uri("http://chainflip-swap.chainflip.io/"), new[] { "1" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new ChainflipPublicSwapMetadataSource(client, https, new[] { "1" }, Guid.Empty));
        }

        [TestMethod]
        public void PublicSwapSource_FromJson_RejectsExtraSignerFields()
        {
            Assert.ThrowsException<ArgumentException>(() => ChainflipPublicSwapMetadataSource.FromJson(
                $"{{\"schema\":1,\"apiUrl\":\"https://chainflip-swap.chainflip.io/\",\"swapIds\":[\"1\"],\"sourceOwner\":\"{Guid.NewGuid()}\",\"privateKey\":\"x\"}}"));
        }

        [TestMethod]
        public async Task PublicSwapSource_UnreachableHttpsEndpoint_ActivationFails()
        {
            using var source = ChainflipPublicSwapMetadataSource.FromJson(
                $"{{\"schema\":1,\"apiUrl\":\"https://127.0.0.1:1/\",\"swapIds\":[\"42\"],\"sourceOwner\":\"{Guid.NewGuid()}\"}}");
            var result = await source.ActivateQuerySourceAsync(CancellationToken.None);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", result.ErrorCode);
            Assert.IsFalse(source.IsProviderActivated);
        }
    }
}

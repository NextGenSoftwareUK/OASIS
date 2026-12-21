using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.AxelarOASIS;

namespace NextGenSoftware.OASIS.API.Providers.AxelarOASIS.UnitTests
{
    [TestClass]
    public class AxelarOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_DeclaresAxelarNetworkProvider()
        {
            var provider = new AxelarOASIS();
            Assert.AreEqual("AxelarOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.AxelarOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task GetTransfersBySourceTx_BlankHash_IsError()
        {
            var result = await new AxelarOASIS(Unreachable).GetTransfersBySourceTxAsync("  ");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "source transaction hash is required");
        }

        [TestMethod]
        public async Task GetTransfersByAddress_BlankAddress_IsError()
        {
            var result = await new AxelarOASIS(Unreachable).GetTransfersByAddressAsync("");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "address is required");
        }

        [TestMethod]
        public async Task Activate_UnreachableEndpoint_FailsAndStaysInactive()
        {
            var provider = new AxelarOASIS(Unreachable);
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(result.Message, "searchGMP failed");
        }

        [TestMethod]
        public async Task GetTransferByMessageId_UnreachableEndpoint_IsError()
        {
            var result = await new AxelarOASIS(Unreachable).GetTransferByMessageIdAsync("0xabc-1");
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
        }

        [TestMethod]
        public async Task ActivateQuerySource_WithoutCatalogue_IsSourceUnavailable()
        {
            var result = await new AxelarOASIS(Unreachable).ActivateQuerySourceAsync(CancellationToken.None);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", result.ErrorCode);
        }

        [TestMethod]
        public void PublicQueryConfiguration_RejectsUnknownFieldsAndBadHeightCounts()
        {
            var owner = Guid.NewGuid();
            Assert.ThrowsException<ArgumentException>(() => AxelarOASIS.FromPublicQueryConfiguration(
                $"{{\"schema\":1,\"heights\":[1],\"sourceOwner\":\"{owner}\",\"apiKey\":\"x\"}}"));
            Assert.ThrowsException<ArgumentException>(() => AxelarOASIS.FromPublicQueryConfiguration(
                $"{{\"schema\":2,\"heights\":[1],\"sourceOwner\":\"{owner}\"}}"));
            Assert.ThrowsException<ArgumentException>(() => AxelarOASIS.FromPublicQueryConfiguration(
                $"{{\"schema\":1,\"heights\":[],\"sourceOwner\":\"{owner}\"}}"));
            Assert.ThrowsException<ArgumentException>(() => AxelarPublicBlockSource.FromJson(
                $"{{\"schema\":1,\"heights\":[1,2,3,4,5,6,7,8,9],\"sourceOwner\":\"{owner}\"}}"));
        }

        [TestMethod]
        public void PublicBlockSource_RejectsDuplicateOrNonPositiveHeightsAndEmptyOwner()
        {
            Assert.ThrowsException<ArgumentException>(() => new AxelarPublicBlockSource(new long[] { 5, 5 }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new AxelarPublicBlockSource(new long[] { 0 }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new AxelarPublicBlockSource(new long[] { 1 }, Guid.Empty));
        }

        [TestMethod]
        public async Task PublicBlockSource_ValidConfiguration_RefusesQueryWithoutPlan()
        {
            using var source = AxelarPublicBlockSource.FromJson($"{{\"schema\":1,\"heights\":[100,200],\"sourceOwner\":\"{Guid.NewGuid()}\"}}");
            Assert.AreEqual(ProviderType.AxelarOASIS, source.QueryProviderType);
            Assert.IsFalse(source.IsProviderActivated);
            var result = await source.ExecuteCosmicQueryAsync<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>(null);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", result.ErrorCode);
        }

        [TestMethod]
        public async Task Deactivate_ClearsActivation()
        {
            var provider = new AxelarOASIS(Unreachable);
            var result = await provider.DeActivateProviderAsync();
            Assert.IsFalse(result.IsError);
            Assert.IsTrue(result.Result);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}

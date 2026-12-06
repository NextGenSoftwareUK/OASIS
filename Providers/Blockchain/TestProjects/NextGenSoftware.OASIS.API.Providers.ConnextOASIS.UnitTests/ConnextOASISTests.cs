using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.ConnextOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ConnextOASIS.UnitTests
{
    [TestClass]
    public class ConnextOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_DeclaresConnextProvider()
        {
            var provider = new ConnextOASIS();
            Assert.AreEqual("ConnextOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.ConnextOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Blockchain, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Activate_UnreachablePostgrest_IsError()
        {
            var result = await new ConnextOASIS(Unreachable).ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
            StringAssert.Contains(result.Message, "activation failed");
        }

        [TestMethod]
        public async Task LoadHolonByTransferId_UnreachablePostgrest_IsError()
        {
            var result = await new ConnextOASIS(Unreachable).LoadHolonAsync("0xabc");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "key=0xabc");
        }

        [TestMethod]
        public async Task GetTransactionStatus_UnreachablePostgrest_IsError()
        {
            var result = await new ConnextOASIS(Unreachable).GetTransactionStatusAsync("0xabc");
            Assert.IsTrue(result.IsError);
        }

        [TestMethod]
        public async Task RecordStoreMembers_RefuseInsteadOfAcknowledging()
        {
            var provider = new ConnextOASIS(Unreachable);
            var save = await provider.SaveHolonAsync(new Holon { Name = "x" });
            Assert.IsTrue(save.IsError);
            StringAssert.Contains(save.Message, "no OASIS record store");
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await provider.LoadAllHolonsAsync()).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.SearchAsync(null)).IsError);
        }

        [TestMethod]
        public async Task TokenOperations_AreUnsupportedErrors()
        {
            var provider = new ConnextOASIS(Unreachable);
            Assert.IsTrue((await provider.SendTokenAsync(null)).IsError);
            Assert.IsTrue((await provider.MintTokenAsync(null)).IsError);
            Assert.IsTrue((await provider.WithdrawAsync(1m, "0x0", "k")).IsError);
        }

        [TestMethod]
        public async Task GetBalance_WithoutRpcUrl_IsError()
        {
            var result = await new ConnextOASIS(Unreachable).GetBalanceAsync(null);
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "rpcUrl");
        }

        [TestMethod]
        public async Task GetTransactions_WithoutWallet_IsError()
        {
            var result = await new ConnextOASIS(Unreachable).GetTransactionsAsync(null);
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "WalletAddress is required");
        }

        [TestMethod]
        public async Task GenerateKeyPair_ProducesEvmAddressAndKeys()
        {
            var result = await new ConnextOASIS(Unreachable).GenerateKeyPairAsync();
            Assert.IsFalse(result.IsError);
            StringAssert.Matches(result.Result.WalletAddressLegacy, new System.Text.RegularExpressions.Regex("^0x[0-9a-fA-F]{40}$"));
            Assert.IsFalse(string.IsNullOrEmpty(result.Result.PrivateKey));
            Assert.AreEqual(130, result.Result.PublicKey.Length); // uncompressed secp256k1 key: 04 + 64 bytes
        }

        [TestMethod]
        public async Task PublicQueryConfiguration_RejectsSignerFieldsAndUnconfiguredActivation()
        {
            Assert.ThrowsException<ArgumentException>(() => ConnextOASIS.FromPublicQueryConfiguration("{\"schema\":1,\"privateKey\":\"x\"}"));
            Assert.ThrowsException<ArgumentException>(() => ConnextPublicOriginMetadataSource.FromJson("{\"schema\":1}"));
            var result = await new ConnextOASIS(Unreachable).ActivateQuerySourceAsync(CancellationToken.None);
            Assert.IsTrue(result.IsError);
        }
    }
}

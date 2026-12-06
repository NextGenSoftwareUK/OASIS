using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using Provider = NextGenSoftware.OASIS.API.Providers.FlowOASIS.FlowOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS.UnitTests
{
    [TestClass]
    public class FlowOASISTests
    {
        private const string Loopback = "http://127.0.0.1:1";

        [TestMethod]
        public void Constructor_SetsProviderIdentity()
        {
            var p = new Provider(Loopback);
            Assert.AreEqual("FlowOASIS", p.ProviderName);
            Assert.AreEqual(PT.FlowOASIS, p.ProviderType.Value);
        }

        [TestMethod]
        public void ConfiguredConstructor_ValidatesSignerKeyAddressAndEncryptionKey()
        {
            var key = new string('1', 64);
            Assert.ThrowsException<ArgumentException>(() =>
                new Provider(Loopback, "0xf8d6e0586b0a20c7", "0xf8d6e0586b0a20c7", "aa", new byte[32]));
            Assert.ThrowsException<ArgumentException>(() =>
                new Provider(Loopback, "0x1234", "0xf8d6e0586b0a20c7", key, new byte[32]));
            Assert.ThrowsException<ArgumentNullException>(() =>
                new Provider(Loopback, "0xf8d6e0586b0a20c7", "0xf8d6e0586b0a20c7", key, null));
        }

        [TestMethod]
        public async Task Unconfigured_ActivationFailsExplicitly()
        {
            var p = new Provider(Loopback);
            var r = await p.ActivateProviderAsync();
            Assert.IsTrue(r.IsError);
            Assert.IsFalse(p.IsProviderActivated);
        }

        [TestMethod]
        public async Task Unconfigured_SaveAndLoadAreErrorsNotEchoes()
        {
            var p = new Provider(Loopback);
            var save = await p.SaveHolonAsync(new Holon { Name = "h" });
            Assert.IsTrue(save.IsError);
            var load = await p.LoadHolonAsync(Guid.NewGuid());
            Assert.IsTrue(load.IsError);
            Assert.IsNull(load.Result);
        }

        [TestMethod]
        public async Task SendToken_ValidatesRequiredFields()
        {
            var p = new Provider(Loopback);
            Assert.IsTrue((await p.SendTokenAsync(null)).IsError);
            var r = await p.SendTokenAsync(new SendWeb3TokenRequest { FromWalletAddress = "0x01", ToWalletAddress = "0x02", OwnerPrivateKey = "k", Amount = 0 });
            Assert.IsTrue(r.IsError);
            StringAssert.Contains(r.Message, "positive Amount");
        }

        [TestMethod]
        public async Task GetBalance_RequiresAddressAndFailsOnUnreachableNode()
        {
            var p = new Provider(Loopback);
            var missing = await p.GetBalanceAsync(new GetWeb3WalletBalanceRequest());
            Assert.IsTrue(missing.IsError);
            StringAssert.Contains(missing.Message, "WalletAddress is required");
            var unreachable = await p.GetBalanceAsync(new GetWeb3WalletBalanceRequest { WalletAddress = "f8d6e0586b0a20c7" });
            Assert.IsTrue(unreachable.IsError);
        }

        [TestMethod]
        public async Task GenerateKeyPair_ProducesP256KeyMaterial()
        {
            var r = await new Provider(Loopback).GenerateKeyPairAsync();
            Assert.IsFalse(r.IsError, r.Message);
            Assert.AreEqual(64, r.Result.PrivateKey.Length);
            Assert.AreEqual(128, r.Result.PublicKey.Length);
            StringAssert.Matches(r.Result.PublicKey, new System.Text.RegularExpressions.Regex("^[0-9a-f]+$"));
        }

        [TestMethod]
        public async Task UnimplementedTokenOperations_AreErrors()
        {
            var p = new Provider(Loopback);
            Assert.IsTrue((await p.MintTokenAsync(null)).IsError);
            Assert.IsTrue((await p.BurnTokenAsync(null)).IsError);
            Assert.IsTrue((await p.LockTokenAsync(null)).IsError);
            Assert.IsTrue((await p.UnlockTokenAsync(null)).IsError);
        }
    }
}

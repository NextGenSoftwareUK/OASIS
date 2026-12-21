using System;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.ImmutableZkEVMOASIS;
using Provider = NextGenSoftware.OASIS.API.Providers.ImmutableZkEVMOASIS.ImmutableZkEVMOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;
using PC = NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory;

namespace NextGenSoftware.OASIS.API.Providers.ImmutableZkEVMOASIS.UnitTests
{
    [TestClass]
    public class ImmutableZkEVMOASISTests
    {
        // Deterministic test-only secp256k1 key; never funded, used only to reach the RPC step.
        private const string TestKey = "0x4c0883a69102937d6231471b5dbb6204fe5129617082792ae468d01a3f362318";
        private const string TestContract = "0x0000000000000000000000000000000000000001";

        [TestMethod]
        public void ChainIdConstant_MatchesPublishedNetwork()
        {
            Assert.AreEqual(13371, Provider.MainnetChainId);
        }

        [TestMethod]
        public void Constructor_SetsIdentityAndEvmCapabilities()
        {
            var p = new Provider();
            Assert.AreEqual("ImmutableZkEVMOASIS", p.ProviderName);
            Assert.AreEqual(PT.ImmutableZkEVMOASIS, p.ProviderType.Value);
            Assert.AreEqual(PC.StorageAndNetwork, p.ProviderCategory.Value);
            var caps = p.ProviderCapabilities.Select(c => c.Value).ToList();
            CollectionAssert.Contains(caps, PC.EVMBlockchain);
            CollectionAssert.Contains(caps, PC.NFT);
            CollectionAssert.Contains(caps, PC.Storage);
        }

        [TestMethod]
        public void Constructor_RejectsNonPositiveChainId()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new Provider("http://127.0.0.1:1", TestKey, TestContract, BigInteger.Zero));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new Provider("http://127.0.0.1:1", TestKey, TestContract, BigInteger.MinusOne));
        }

        [TestMethod]
        public async Task Activate_WithoutKeyOrContract_IsErrorAndNotActivated()
        {
            var p = new Provider();
            var r = await p.ActivateProviderAsync();
            Assert.IsTrue(r.IsError);
            Assert.IsFalse(p.IsProviderActivated);
            StringAssert.Contains(r.Message, "private key and deployed contract address");
        }

        [TestMethod]
        public async Task Activate_AgainstUnreachableRpc_IsErrorAndNotActivated()
        {
            var p = new Provider("http://127.0.0.1:1", TestKey, TestContract);
            var r = await p.ActivateProviderAsync();
            Assert.IsTrue(r.IsError);
            Assert.IsFalse(r.Result);
            Assert.IsFalse(p.IsProviderActivated);
        }

        [TestMethod]
        public void PublicAccountSource_AcceptsProfileRpcAndChain()
        {
            using var client = new HttpClient();
            using var source = new ImmutableZkEVMPublicAccountMetadataSource(client, new Uri("https://rpc.immutable.com/"), "0x343b",
                new[] { "0x0000000000000000000000000000000000000001" }, Guid.NewGuid());
            Assert.IsFalse(source.IsProviderActivated);
        }

        [TestMethod]
        public void PublicAccountSource_RejectsWrongChainPlainHttpAndBadAddress()
        {
            using var client = new HttpClient();
            var addr = new[] { "0x0000000000000000000000000000000000000001" };
            Assert.ThrowsException<ArgumentException>(() => new ImmutableZkEVMPublicAccountMetadataSource(client, new Uri("https://rpc.immutable.com/"), "0x1", addr, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new ImmutableZkEVMPublicAccountMetadataSource(client, new Uri("https://rpc.immutable.com/".Replace("https", "http")), "0x343b", addr, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new ImmutableZkEVMPublicAccountMetadataSource(client, new Uri("https://rpc.immutable.com/"), "0x343b", new[] { "0xABC" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new ImmutableZkEVMPublicAccountMetadataSource(client, new Uri("https://rpc.immutable.com/"), "0x343b", addr, Guid.Empty));
        }
    }
}

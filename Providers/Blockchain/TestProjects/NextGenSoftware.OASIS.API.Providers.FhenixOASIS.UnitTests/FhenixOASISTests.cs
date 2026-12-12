using System;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.FhenixOASIS;
using Provider = NextGenSoftware.OASIS.API.Providers.FhenixOASIS.FhenixOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;
using PC = NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory;

namespace NextGenSoftware.OASIS.API.Providers.FhenixOASIS.UnitTests
{
    [TestClass]
    public class FhenixOASISTests
    {
        // Deterministic test-only secp256k1 key; never funded, used only to reach the RPC step.
        private const string TestKey = "0x4c0883a69102937d6231471b5dbb6204fe5129617082792ae468d01a3f362318";
        private const string TestContract = "0x0000000000000000000000000000000000000001";

        [TestMethod]
        public void ChainIdConstant_MatchesPublishedNetwork()
        {
            Assert.AreEqual(8008135, Provider.HeliumChainId);
        }

        [TestMethod]
        public void Constructor_SetsIdentityAndEvmCapabilities()
        {
            var p = new Provider();
            Assert.AreEqual("FhenixOASIS", p.ProviderName);
            Assert.AreEqual(PT.FhenixOASIS, p.ProviderType.Value);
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

    }
}

namespace NextGenSoftware.OASIS.API.Providers.FhenixOASIS.UnitTests
{
    [TestClass]
    public class FhenixPublicTaskManagerSourceTests
    {
        [TestMethod]
        public void Constructor_AcceptsQualifiedCoFheChains()
        {
            using var source = new FhenixPublicTaskManagerSource(new[] { "11155111", "84532" }, Guid.NewGuid());
            Assert.AreEqual(PT.FhenixOASIS, source.QueryProviderType);
            Assert.IsFalse(source.IsProviderActivated);
        }

        [TestMethod]
        public void Constructor_RejectsUnsupportedDuplicateOrOwnerlessChains()
        {
            Assert.ThrowsException<ArgumentException>(() => new FhenixPublicTaskManagerSource(new[] { "8008135" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new FhenixPublicTaskManagerSource(new[] { "1", "1" }, Guid.NewGuid()));
            Assert.ThrowsException<ArgumentException>(() => new FhenixPublicTaskManagerSource(new[] { "1" }, Guid.Empty));
        }

        [TestMethod]
        public void FromJson_RejectsExtraFields()
        {
            Assert.ThrowsException<ArgumentException>(() => FhenixPublicTaskManagerSource.FromJson(
                "{\"schema\":1,\"chainIds\":[\"1\"],\"sourceOwner\":\"" + Guid.NewGuid() + "\",\"rpcKey\":\"x\"}"));
        }
    }
}

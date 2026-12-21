using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ReclaimProtocolOASIS.IntegrationTests
{
    /// <summary>Real calls to the Reclaim backend and the on-chain Reclaim verifier contracts.</summary>
    [TestClass]
    public class ReclaimProtocolOASISIntegrationTests
    {
        private const string ProviderHash = "0x4c20776ae89ab7eead49e4e393f4e07348a4d85e21869201aa6eea6e2bc07f5b";
        private static readonly string Proof = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "reclaim-proof.json"));

        [TestMethod]
        public async Task Unreachable_backend_fails_activation_and_verification()
        {
            var provider = new ReclaimProtocolOASIS("http://127.0.0.1:1");
            var activation = await provider.ActivateProviderAsync();
            Assert.IsTrue(activation.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            var verify = await provider.VerifyProofAsync(Proof, ProviderHash);
            Assert.IsTrue(verify.IsError, "a proof must not verify when the attestor registry cannot be read");
        }

        [TestMethod]
        public void Verifier_catalogue_rejects_unknown_networks_and_empty_owner()
        {
            Assert.ThrowsException<ArgumentException>(() => ReclaimVerifierQuerySource.LogicalId(Guid.NewGuid(), "solana"));
            Assert.ThrowsException<ArgumentException>(() => ReclaimVerifierQuerySource.LogicalId(Guid.Empty, "base"));
            Assert.AreNotEqual(Guid.Empty, ReclaimVerifierQuerySource.LogicalId(Guid.NewGuid(), "base"));
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_backend_lists_attestors_and_activates()
        {
            var provider = new ReclaimProtocolOASIS();
            var attestors = await provider.GetAttestorsAsync();
            Assert.IsFalse(attestors.IsError, attestors.Message);
            Assert.IsTrue(attestors.Result.Count > 0);
            foreach (var a in attestors.Result) StringAssert.Matches(a, new System.Text.RegularExpressions.Regex("^0x[0-9a-f]{40}$"));
            var activation = await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError, activation.Message);
            Assert.IsTrue(provider.IsProviderActivated);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_genuine_proof_verifies_and_a_wrong_provider_hash_is_rejected()
        {
            var provider = new ReclaimProtocolOASIS();
            var good = await provider.VerifyProofAsync(Proof, ProviderHash);
            Assert.IsFalse(good.IsError, good.Message);
            Assert.AreEqual("0x51c192777d45010e9318c0e1eb2fefc0bc5a444f59e3d3e5a11e9a3d1b98e10c", good.Result.Identifier);
            var wrong = await provider.VerifyProofAsync(Proof, "0x" + new string('0', 64));
            Assert.IsTrue(wrong.IsError);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_verifier_query_source_activates_against_base_mainnet()
        {
            using var source = new ReclaimVerifierQuerySource(Guid.Parse("9c3e1f02-0b7d-4f5a-8e66-1d2c3b4a5f60"));
            var result = await source.ActivateQuerySourceAsync();
            Assert.IsFalse(result.IsError, result.Exception?.ToString() ?? result.Message);
            Assert.IsTrue(source.IsProviderActivated);
        }
    }
}

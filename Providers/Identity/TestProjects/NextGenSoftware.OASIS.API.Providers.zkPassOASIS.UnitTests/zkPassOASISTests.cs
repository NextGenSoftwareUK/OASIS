using System;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nethereum.Signer;
using Nethereum.Util;
using NextGenSoftware.OASIS.API.Providers.zkPassOASIS;

namespace NextGenSoftware.OASIS.API.Providers.zkPassOASIS.UnitTests
{
    /// <summary>
    /// zkPassOASIS.Verify against attestations signed with real secp256k1 keys in the TransGate EVM layout, so every
    /// recovery, policy and malformed-field path runs. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class zkPassOASISTests
    {
        private const string Schema = "c7eab8b7d7e44b05b41b613fe548edf5";
        private const string TaskId = "1a2b3c4d5e6f";
        private static readonly EthECKey AllocatorKey = EthECKey.GenerateKey();
        private static readonly EthECKey ValidatorKey = EthECKey.GenerateKey();
        private static readonly string Recipient = EthECKey.GenerateKey().GetPublicAddress();
        private static readonly string UserHash = "0x" + new string('1', 64);
        private static readonly string FieldsHash = "0x" + new string('2', 64);

        private static byte[] Word(string ascii) { byte[] w = new byte[32]; Encoding.ASCII.GetBytes(ascii).CopyTo(w, 0); return w; }
        private static byte[] AddressWord(string address) { byte[] w = new byte[32]; Convert.FromHexString(address[2..]).CopyTo(w, 12); return w; }
        private static string Sign(byte[] message, EthECKey key) => new EthereumMessageSigner().Sign(Sha3Keccack.Current.CalculateHash(message), key);

        private static ZkPassEvmProof Proof(string schema = Schema, string recipient = null, EthECKey allocator = null, EthECKey validator = null)
        {
            recipient ??= Recipient;
            validator ??= ValidatorKey;
            string validatorAddress = validator.GetPublicAddress();
            byte[] allocatorMessage = Word(TaskId).Concat(Word(schema)).Concat(AddressWord(validatorAddress)).ToArray();
            byte[] validatorMessage = Word(TaskId).Concat(Word(schema)).Concat(Convert.FromHexString(UserHash[2..]))
                .Concat(Convert.FromHexString(FieldsHash[2..])).Concat(AddressWord(recipient)).ToArray();
            return new ZkPassEvmProof(TaskId, UserHash, FieldsHash, recipient, AllocatorKey.GetPublicAddress(),
                Sign(allocatorMessage, allocator ?? AllocatorKey), validatorAddress, Sign(validatorMessage, validator));
        }

        private static zkPassOASIS Verifier()
        {
            zkPassOASIS verifier = new zkPassOASIS(AllocatorKey.GetPublicAddress());
            Assert.IsTrue(verifier.ActivateProvider().Result);
            return verifier;
        }

        [TestMethod]
        public void ValidAttestation_Verifies()
        {
            var result = Verifier().Verify(Proof(), Schema, Recipient.ToLowerInvariant());
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(result.Result);
        }

        [TestMethod]
        public void InactiveVerifier_Refuses()
        {
            zkPassOASIS verifier = Verifier();
            Assert.IsTrue(verifier.DeActivateProvider().Result);
            StringAssert.Contains(verifier.Verify(Proof(), Schema, Recipient).Message, "Activate");
        }

        [TestMethod]
        public void WrongRecipientOrUntrustedAllocator_FailsThePolicy()
        {
            string other = EthECKey.GenerateKey().GetPublicAddress();
            StringAssert.Contains(Verifier().Verify(Proof(), Schema, other).Message, "recipient or allocator");
            StringAssert.Contains(new zkPassOASIS().ActivateAndVerify(Proof(), Schema, Recipient).Message, "recipient or allocator");
        }

        [TestMethod]
        public void SchemaMismatchOrForgedSignatures_AreRejected()
        {
            StringAssert.Contains(Verifier().Verify(Proof(), "otherschema", Recipient).Message, "allocator signature");
            StringAssert.Contains(Verifier().Verify(Proof(allocator: EthECKey.GenerateKey()), Schema, Recipient).Message, "allocator signature");

            ZkPassEvmProof good = Proof();
            ZkPassEvmProof forged = good with { ValidatorSignature = Proof(validator: EthECKey.GenerateKey()).ValidatorSignature };
            StringAssert.Contains(Verifier().Verify(forged, Schema, Recipient).Message, "validator signature");
        }

        [TestMethod]
        public void MalformedFields_AreReportedNotThrown()
        {
            ZkPassEvmProof good = Proof();
            string zero = "0x" + new string('0', 40);
            foreach (var (proof, recipient, expected) in new (ZkPassEvmProof, string, string)[]
            {
                (null, Recipient, "malformed"),
                (good, zero, "malformed"),
                (good, "0x1234", "malformed"),
                (good with { TaskId = new string('a', 33) }, Recipient, "malformed"),
                (good with { TaskId = "has space" }, Recipient, "malformed"),
                (good with { AllocatorSignature = "0x" + new string('a', 130) }, Recipient, "malformed"),
                (good with { UserHash = "0x" + new string('z', 64) }, Recipient, "hexadecimal"),
            })
            {
                var result = Verifier().Verify(proof, Schema, recipient);
                Assert.IsTrue(result.IsError);
                Assert.IsFalse(result.Result);
                StringAssert.Contains(result.Message, expected);
            }
        }

        [TestMethod]
        public void HighSSignature_IsRejectedAsNonCanonical()
        {
            ZkPassEvmProof good = Proof();
            byte[] sig = Convert.FromHexString(good.AllocatorSignature[2..]);
            for (int i = 32; i < 64; i++) sig[i] = 0xFF;
            var result = Verifier().Verify(good with { AllocatorSignature = "0x" + Convert.ToHexString(sig) }, Schema, Recipient);
            StringAssert.Contains(result.Message, "malformed");
        }

        [TestMethod]
        public void Provider_DescribesItselfAsAnIdentityVerifier()
        {
            zkPassOASIS verifier = new zkPassOASIS();
            Assert.AreEqual("zkPassOASIS", verifier.ProviderName);
            Assert.IsTrue(verifier.ActivateProviderAsync().Result.Result);
            Assert.IsTrue(verifier.DeActivateProviderAsync().Result.Result);
            Assert.IsFalse(verifier.IsProviderActivated);
        }
    }

    internal static class zkPassOASISTestExtensions
    {
        public static NextGenSoftware.OASIS.Common.OASISResult<bool> ActivateAndVerify(this zkPassOASIS verifier, ZkPassEvmProof proof, string schema, string recipient)
        {
            verifier.ActivateProvider();
            return verifier.Verify(proof, schema, recipient);
        }
    }
}

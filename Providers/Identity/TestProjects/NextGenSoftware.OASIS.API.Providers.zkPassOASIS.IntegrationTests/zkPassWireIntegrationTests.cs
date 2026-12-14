using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nethereum.Signer;
using Nethereum.Util;

namespace NextGenSoftware.OASIS.API.Providers.zkPassOASIS.IntegrationTests
{
    /// <summary>
    /// A real signed attestation travels as JSON (as TransGate delivers it) into the real verifier. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class zkPassWireIntegrationTests
    {
        private const string Schema = "c7eab8b7d7e44b05b41b613fe548edf5";
        private const string TaskId = "1a2b3c4d5e6f";
        private static byte[] Word(string a) { var w = new byte[32]; Encoding.ASCII.GetBytes(a).CopyTo(w, 0); return w; }
        private static byte[] AddressWord(string a) { var w = new byte[32]; Convert.FromHexString(a[2..]).CopyTo(w, 12); return w; }
        private static string Sign(byte[] m, EthECKey k) => new EthereumMessageSigner().Sign(Sha3Keccack.Current.CalculateHash(m), k);

        private static (string Json, string Allocator, string Recipient) Issue()
        {
            var allocator = EthECKey.GenerateKey();
            var validator = EthECKey.GenerateKey();
            var recipient = EthECKey.GenerateKey().GetPublicAddress();
            var userHash = "0x" + new string('1', 64);
            var fieldsHash = "0x" + new string('2', 64);
            var validatorAddress = validator.GetPublicAddress();
            var allocatorMessage = Word(TaskId).Concat(Word(Schema)).Concat(AddressWord(validatorAddress)).ToArray();
            var validatorMessage = Word(TaskId).Concat(Word(Schema)).Concat(Convert.FromHexString(userHash[2..]))
                .Concat(Convert.FromHexString(fieldsHash[2..])).Concat(AddressWord(recipient)).ToArray();
            var proof = new ZkPassEvmProof(TaskId, userHash, fieldsHash, recipient, allocator.GetPublicAddress(),
                Sign(allocatorMessage, allocator), validatorAddress, Sign(validatorMessage, validator));
            return (JsonSerializer.Serialize(proof), allocator.GetPublicAddress(), recipient);
        }

        [TestMethod]
        public void JsonDeliveredAttestation_VerifiesForItsRecipientOnly()
        {
            var (json, allocator, recipient) = Issue();
            var proof = JsonSerializer.Deserialize<ZkPassEvmProof>(json);
            var verifier = new zkPassOASIS(allocator);
            Assert.IsTrue(verifier.ActivateProvider().Result);

            Assert.IsTrue(verifier.Verify(proof, Schema, recipient).Result);
            Assert.IsTrue(verifier.Verify(proof, Schema, EthECKey.GenerateKey().GetPublicAddress()).IsError);
        }

        [TestMethod]
        public void JsonUsesTheTransGateFieldNames()
        {
            var (json, _, _) = Issue();
            foreach (var name in new[] { "taskId", "uHash", "publicFieldsHash", "recipient", "allocatorAddress", "allocatorSignature", "validatorAddress", "validatorSignature" })
                StringAssert.Contains(json, "\"" + name + "\"");
        }
    }
}

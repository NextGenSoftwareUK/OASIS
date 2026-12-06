using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using Nethereum.Signer;
using Nethereum.Util;
using NextGenSoftware.OASIS.API.Providers.zkPassOASIS;

// End-to-end harness: sign a TransGate-layout attestation with real secp256k1 keys, carry it through JSON as the wire would,
// and verify it with the real provider. A tampered copy must be refused. Signed: Tess (Claude).
const string schema = "c7eab8b7d7e44b05b41b613fe548edf5";
const string taskId = "1a2b3c4d5e6f";
static byte[] Word(string ascii) { var w = new byte[32]; Encoding.ASCII.GetBytes(ascii).CopyTo(w, 0); return w; }
static byte[] AddressWord(string a) { var w = new byte[32]; Convert.FromHexString(a[2..]).CopyTo(w, 12); return w; }
static string Sign(byte[] m, EthECKey k) => new EthereumMessageSigner().Sign(Sha3Keccack.Current.CalculateHash(m), k);

var allocator = EthECKey.GenerateKey();
var validator = EthECKey.GenerateKey();
var recipient = EthECKey.GenerateKey().GetPublicAddress();
var userHash = "0x" + new string('1', 64);
var fieldsHash = "0x" + new string('2', 64);
var validatorAddress = validator.GetPublicAddress();
var allocatorMessage = Word(taskId).Concat(Word(schema)).Concat(AddressWord(validatorAddress)).ToArray();
var validatorMessage = Word(taskId).Concat(Word(schema)).Concat(Convert.FromHexString(userHash[2..]))
    .Concat(Convert.FromHexString(fieldsHash[2..])).Concat(AddressWord(recipient)).ToArray();
var proof = new ZkPassEvmProof(taskId, userHash, fieldsHash, recipient, allocator.GetPublicAddress(),
    Sign(allocatorMessage, allocator), validatorAddress, Sign(validatorMessage, validator));
var wire = JsonSerializer.Deserialize<ZkPassEvmProof>(JsonSerializer.Serialize(proof));

var verifier = new zkPassOASIS(allocator.GetPublicAddress());
if (!verifier.ActivateProvider().Result) { Console.Error.WriteLine("FAIL: activation"); return 1; }
var ok = verifier.Verify(wire, schema, recipient);
if (ok.IsError || !ok.Result) { Console.Error.WriteLine("FAIL: valid proof refused: " + ok.Message); return 2; }
var tampered = verifier.Verify(wire with { PublicFieldsHash = "0x" + new string('3', 64) }, schema, recipient);
if (!tampered.IsError || tampered.Result) { Console.Error.WriteLine("FAIL: tampered proof accepted"); return 3; }
Console.WriteLine("PASS: signed attestation verified after a JSON round trip and a tampered copy was refused");
return 0;

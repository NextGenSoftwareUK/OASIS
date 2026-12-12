using System.Security.Cryptography;
using NextGenSoftware.OASIS.Edge.Messaging;

// End-to-end run of OASIS message encryption with real keys: three devices (Alice's, Bob's and an outsider's), one
// sealed message, decryption on every recipient device, refusal everywhere else, and the safety number both people
// compare. Exit code 0 only when every check holds.
var failures = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}"); if (!ok) failures++; }
bool Throws(Action action) { try { action(); return false; } catch (CryptographicException) { return true; } }

var alice = EdgeDeviceIdentity.Create(Guid.NewGuid());
var bob = EdgeDeviceIdentity.Create(Guid.NewGuid());
var outsider = EdgeDeviceIdentity.Create(Guid.NewGuid());
var aliceAvatar = Guid.NewGuid();
var messageId = Guid.NewGuid();
const string plain = "Meet at the portal at 9 ✓";

var recipients = new[]
{
    new EdgeDevicePublicKey { DeviceId = bob.DeviceId, PublicKey = bob.PublicKey },
    new EdgeDevicePublicKey { DeviceId = alice.DeviceId, PublicKey = alice.PublicKey }
};
var sealedContent = EdgeMessageCrypto.Encrypt(plain, messageId, aliceAvatar, alice.DeviceId, recipients);

Check("envelope carries the oasis-e2e:v1: prefix", EdgeMessageCrypto.IsEncrypted(sealedContent));
Check("envelope contains no plain text", !sealedContent.Contains(plain) &&
    !System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(sealedContent[EdgeMessageCrypto.Prefix.Length..])).Contains(plain));
Check("recipient device decrypts", EdgeMessageCrypto.Decrypt(sealedContent, messageId, aliceAvatar, bob) == plain);
Check("sender's own device decrypts", EdgeMessageCrypto.Decrypt(sealedContent, messageId, aliceAvatar, alice) == plain);
Check("outsider device is refused", Throws(() => EdgeMessageCrypto.Decrypt(sealedContent, messageId, aliceAvatar, outsider)));
Check("re-labelled message id is refused", Throws(() => EdgeMessageCrypto.Decrypt(sealedContent, Guid.NewGuid(), aliceAvatar, bob)));
Check("re-labelled sender is refused", Throws(() => EdgeMessageCrypto.Decrypt(sealedContent, messageId, Guid.NewGuid(), bob)));

var number = EdgeKeyFingerprint.SafetyNumber(alice.PublicKey, bob.PublicKey);
Console.WriteLine($"      safety number: {number}");
Check("safety number is the same from both sides", number == EdgeKeyFingerprint.SafetyNumber(bob.PublicKey, alice.PublicKey));
Check("a swapped key changes the safety number", number != EdgeKeyFingerprint.SafetyNumber(alice.PublicKey, outsider.PublicKey));

Console.WriteLine(failures == 0 ? "All checks passed." : $"{failures} check(s) failed.");
return failures == 0 ? 0 : 1;

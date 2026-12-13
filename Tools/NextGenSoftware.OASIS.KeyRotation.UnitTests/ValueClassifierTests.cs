using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.KeyRotation.UnitTests;

[TestClass]
public class ValueClassifierTests
{
    private static readonly string Secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    private static readonly ProviderSecretCipher Cipher = new();

    [TestMethod]
    public void Empty_values_are_counted_as_empty()
    {
        Assert.AreEqual(ValueState.Empty, ValueClassifier.Classify(Cipher, null, Keys.OldSettings(false), Keys.NewSettings(false), out _));
        Assert.AreEqual(ValueState.Empty, ValueClassifier.Classify(Cipher, "", Keys.OldSettings(false), Keys.NewSettings(false), out _));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Old_and_new_key_values_are_told_apart_and_give_the_plaintext(bool quantum)
    {
        string old = CoreWalletCrypto.Encrypt(Secret, Keys.OldSettings(quantum));
        string rotated = CoreWalletCrypto.Encrypt(Secret, Keys.NewSettings(quantum));

        Assert.AreEqual(ValueState.OldKey, ValueClassifier.Classify(Cipher, old, Keys.OldSettings(quantum), Keys.NewSettings(quantum), out string? fromOld));
        Assert.AreEqual(Secret, fromOld);
        Assert.AreEqual(ValueState.NewKey, ValueClassifier.Classify(Cipher, rotated, Keys.OldSettings(quantum), Keys.NewSettings(quantum), out string? fromNew));
        Assert.AreEqual(Secret, fromNew);
    }

    [TestMethod]
    public void Without_a_new_key_only_old_key_values_are_readable()
    {
        string rotated = CoreWalletCrypto.Encrypt(Secret, Keys.NewSettings(false));

        Assert.AreEqual(ValueState.OldKey, ValueClassifier.Classify(Cipher, CoreWalletCrypto.Encrypt(Secret, Keys.OldSettings(false)), Keys.OldSettings(false), null, out _));
        Assert.AreEqual(ValueState.Unreadable, ValueClassifier.Classify(Cipher, rotated, Keys.OldSettings(false), null, out string? plaintext));
        Assert.IsNull(plaintext);
    }

    [TestMethod]
    public void Values_under_a_third_key_are_never_taken_for_either_key()
    {
        // CBC has no MAC, so about 1 in 256 wrong-key decryptions has valid padding; the plaintext check must reject them all.
        var third = KeySets.WithKey(Keys.Section(false), Keys.Other);

        for (int i = 0; i < 64; i++)
        {
            string stored = CoreWalletCrypto.Encrypt(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), third);
            Assert.AreEqual(ValueState.Unreadable, ValueClassifier.Classify(Cipher, stored, Keys.OldSettings(false), Keys.NewSettings(false), out _));
        }
    }

    [DataTestMethod]
    [DataRow("not base64 at all!")]
    [DataRow("QUJD")]
    [DataRow("plain text that was never encrypted")]
    public void Plaintext_or_malformed_values_are_unreadable(string stored)
        => Assert.AreEqual(ValueState.Unreadable, ValueClassifier.Classify(Cipher, stored, Keys.OldSettings(false), Keys.NewSettings(false), out _));

    [TestMethod]
    public void A_quantum_value_without_the_quantum_key_is_reported_separately()
    {
        string stored = CoreWalletCrypto.Encrypt(Secret, Keys.OldSettings(quantum: true));
        EncryptionSettings withoutQuantum = Keys.OldSettings(quantum: false);

        Assert.AreEqual(ValueState.QuantumLayerUnreadable, ValueClassifier.Classify(Cipher, stored, withoutQuantum, Keys.NewSettings(false), out _));
        Assert.IsTrue(ValueClassifier.HasQuantumLayer(stored));
    }

    [TestMethod]
    public void A_quantum_value_under_another_quantum_key_is_reported_separately()
    {
        string stored = CoreWalletCrypto.Encrypt(Secret, Keys.OldSettings(quantum: true));
        EncryptionSettings otherQuantum = Keys.OldSettings(quantum: true);
        otherQuantum.QuantumEncryptionKey = Keys.Other;

        Assert.AreEqual(ValueState.QuantumLayerUnreadable, ValueClassifier.Classify(Cipher, stored, otherQuantum, null, out _));
    }

    [TestMethod]
    public void A_value_both_keys_read_is_ambiguous_and_gives_no_plaintext()
    {
        string stored = CoreWalletCrypto.Encrypt(Secret, Keys.OldSettings(false));

        Assert.AreEqual(ValueState.Ambiguous, ValueClassifier.Classify(Cipher, stored, Keys.OldSettings(false), Keys.OldSettings(false), out string? plaintext));
        Assert.IsNull(plaintext);
    }
}

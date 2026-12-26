using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.KeyRotation.UnitTests;

/// <summary>The tool's ciphers must read what Core wrote and write what Core reads, with the real Core helpers.</summary>
[TestClass]
public class FieldCipherTests
{
    private static readonly string WalletKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    private const string Phrase = "synthetic test phrase one two three four five six seven eight nine";

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Wallet_secret_written_by_Core_is_read_and_rewritten_for_Core(bool quantum)
    {
        var cipher = new ProviderSecretCipher();
        string stored = CoreWalletCrypto.Encrypt(WalletKey, Keys.OldSettings(quantum));

        Assert.AreEqual(WalletKey, cipher.TryDecrypt(stored, Keys.OldSettings(quantum)));
        Assert.IsNull(cipher.TryDecrypt(stored, Keys.NewSettings(quantum)), "The new key must not read old-key ciphertext.");

        string rotated = cipher.Encrypt(WalletKey, Keys.NewSettings(quantum));
        Assert.AreEqual(WalletKey, CoreWalletCrypto.Decrypt(rotated, Keys.NewSettings(quantum)), "Core with the new key must read the rotated value.");
        Assert.AreEqual(quantum, rotated.StartsWith(ValueClassifier.QuantumPrefix, StringComparison.Ordinal));
        Assert.AreNotEqual(WalletKey, TryCoreDecrypt(rotated, Keys.OldSettings(quantum)), "The old key must not read the rotated value.");
    }

    /// <summary>CBC has no MAC: a wrong key usually fails on padding but about once in 256 returns noise.</summary>
    private static string? TryCoreDecrypt(string stored, EncryptionSettings settings)
    {
        try
        {
            return CoreWalletCrypto.Decrypt(stored, settings);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    [TestMethod]
    public void Wallet_secret_rotation_keeps_multi_word_recovery_phrases()
    {
        var cipher = new ProviderSecretCipher();
        string rotated = cipher.Encrypt(Phrase, Keys.NewSettings(true));

        Assert.AreEqual(Phrase, CoreWalletCrypto.Decrypt(rotated, Keys.NewSettings(true)));
    }

    [TestMethod]
    public void Wallet_secret_written_before_the_quantum_layer_was_on_is_read_and_gains_it()
    {
        // Core reads both forms (UnwrapQuantumLayer passes unwrapped values through) and writes per the DNA.
        var cipher = new ProviderSecretCipher();
        string bare = CoreWalletCrypto.Encrypt(WalletKey, Keys.OldSettings(quantum: false));

        Assert.AreEqual(WalletKey, cipher.TryDecrypt(bare, Keys.OldSettings(quantum: true)));
        Assert.IsTrue(cipher.Encrypt(WalletKey, Keys.NewSettings(quantum: true)).StartsWith(ValueClassifier.QuantumPrefix, StringComparison.Ordinal));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Password_hash_written_by_Core_is_rewrapped_so_Core_verifies_it_with_the_new_key(bool quantum)
    {
        var cipher = new AvatarPasswordCipher();
        const string password = "correct horse battery staple";
        string stored = PasswordEncryptionHelper.HashPassword(password, Keys.OldSettings(quantum));

        Assert.IsTrue(cipher.CarriesRijndaelLayer(stored, Keys.OldSettings(quantum)));
        string? bcrypt = cipher.TryDecrypt(stored, Keys.OldSettings(quantum));
        Assert.IsNotNull(bcrypt);
        StringAssert.StartsWith(bcrypt, "$2");
        Assert.IsNull(cipher.TryDecrypt(stored, Keys.NewSettings(quantum)));

        string rotated = cipher.Encrypt(bcrypt, Keys.NewSettings(quantum));
        Assert.IsTrue(PasswordEncryptionHelper.VerifyPassword(password, rotated, Keys.NewSettings(quantum)));
        Assert.IsFalse(PasswordEncryptionHelper.VerifyPassword(password, rotated, Keys.OldSettings(quantum)));
        Assert.IsFalse(PasswordEncryptionHelper.VerifyPassword("wrong password", rotated, Keys.NewSettings(quantum)));
    }

    [TestMethod]
    public void Password_prefix_matches_the_Core_Rijndael_layer()
    {
        var rijndaelOnly = KeySets.WithKey(Keys.Section(quantum: false), Keys.Old);
        StringAssert.StartsWith(PasswordEncryptionHelper.EncryptValue("$2a$11$x", rijndaelOnly), AvatarPasswordCipher.RijndaelPrefix);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Password_without_the_Rijndael_layer_is_not_protected_by_this_key(bool quantum)
    {
        var cipher = new AvatarPasswordCipher();
        var hashingSettings = Keys.Section(quantum, rijndaelEnabled: false);
        string stored = PasswordEncryptionHelper.HashPassword("pw", hashingSettings);

        Assert.AreEqual(ValueState.NoRijndaelLayer, ValueClassifier.Classify(cipher, stored, Keys.OldSettings(quantum), Keys.NewSettings(quantum), out _));
    }

    [TestMethod]
    public void Plaintext_check_rejects_control_characters_and_replacement_characters()
    {
        Assert.IsTrue(Plaintexts.IsWellFormed(WalletKey));
        Assert.IsTrue(Plaintexts.IsWellFormed(Phrase));
        Assert.IsTrue(Plaintexts.IsWellFormed("[12,34]\r\n\tkey"));
        Assert.IsTrue(Plaintexts.IsWellFormed("clé privée"));
        Assert.IsFalse(Plaintexts.IsWellFormed(null));
        Assert.IsFalse(Plaintexts.IsWellFormed(string.Empty));
        Assert.IsFalse(Plaintexts.IsWellFormed("a\u0000b"));
        Assert.IsFalse(Plaintexts.IsWellFormed("a\u007Fb"));
        Assert.IsFalse(Plaintexts.IsWellFormed("a�b"));
    }

    [TestMethod]
    public void Settings_copy_replaces_only_the_Rijndael_key_and_keeps_the_quantum_layer()
    {
        var section = Keys.Section(quantum: true, rijndaelEnabled: false, rijndaelKey: Keys.Other);
        section.AdditionalQueryableKeys = new List<string> { "a" };
        EncryptionSettings copy = KeySets.WithKey(section, Keys.New);

        Assert.AreEqual(Keys.New, copy.Rijndael256Key);
        Assert.IsTrue(copy.Rijndael256EncryptionEnabled);
        Assert.IsTrue(copy.QuantumEncryptionEnabled);
        Assert.AreEqual(Keys.Quantum, copy.QuantumEncryptionKey);
        Assert.AreEqual(Keys.Other, section.Rijndael256Key, "The DNA block itself is not changed.");
        CollectionAssert.AreEqual(section.AdditionalQueryableKeys, copy.AdditionalQueryableKeys);
        Assert.AreNotSame(section.AdditionalQueryableKeys, copy.AdditionalQueryableKeys);
    }
}

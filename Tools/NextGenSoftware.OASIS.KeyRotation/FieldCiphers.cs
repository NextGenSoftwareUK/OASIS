using System.Security.Cryptography;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.DNA;
using Rijndael256;
using Rijndael = Rijndael256.Rijndael;

namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>
/// Decrypts and encrypts one kind of stored field with exactly the Core code that reads and writes it at runtime.
/// No cryptography is implemented here.
/// </summary>
internal interface IFieldCipher
{
    /// <summary>
    /// True when the stored value carries the Rijndael layer this key protects. Removes the optional quantum ("qpq:")
    /// layer first, so it throws when that layer cannot be removed.
    /// </summary>
    bool CarriesRijndaelLayer(string stored, EncryptionSettings settings);

    /// <summary>The plaintext when the value decrypts under <paramref name="settings"/> to a well-formed plaintext; otherwise null.</summary>
    string? TryDecrypt(string stored, EncryptionSettings settings);

    /// <summary>The value Core would store for <paramref name="plaintext"/> under <paramref name="settings"/>.</summary>
    string Encrypt(string plaintext, EncryptionSettings settings);
}

/// <summary>
/// Wallet <c>PrivateKey</c> and <c>SecretRecoveryPhrase</c>. Core writes them as
/// <c>PasswordEncryptionHelper.WrapQuantumLayer(Rijndael.Encrypt(secret, Rijndael256Key, KeySize.Aes256), settings)</c>
/// (WalletManager.CreateWalletWithoutSaving, KeyManager.EncryptWalletSecret) and reads them as
/// <c>Rijndael.Decrypt(PasswordEncryptionHelper.UnwrapQuantumLayer(value, settings), Rijndael256Key, KeySize.Aes256)</c>
/// (WalletManager.FilterWallets/ProcessDecryption, KeyManager.DecryptWalletSecret). The Rijndael layer is the
/// Rijndael256.Core package: AES-256-CBC, PKCS7, a key derived from the passphrase with PBKDF2, and a random IV
/// stored in front of the ciphertext; Base64. It carries no MAC and no key id.
/// </summary>
internal sealed class ProviderSecretCipher : IFieldCipher
{
    public bool CarriesRijndaelLayer(string stored, EncryptionSettings settings)
    {
        // Every stored wallet secret is Rijndael ciphertext; only the quantum layer must be removable.
        PasswordEncryptionHelper.UnwrapQuantumLayer(stored, settings);
        return true;
    }

    public string? TryDecrypt(string stored, EncryptionSettings settings)
    {
        string plaintext;
        try
        {
            plaintext = Rijndael.Decrypt(PasswordEncryptionHelper.UnwrapQuantumLayer(stored, settings), settings.Rijndael256Key, KeySize.Aes256);
        }
        catch (Exception cause) when (DecryptionFailures.IsExpected(cause))
        {
            // A wrong key or a value that is not this ciphertext: the classification counts it.
            return null;
        }

        return Plaintexts.IsWellFormed(plaintext) ? plaintext : null;
    }

    public string Encrypt(string plaintext, EncryptionSettings settings)
        => PasswordEncryptionHelper.WrapQuantumLayer(Rijndael.Encrypt(plaintext, settings.Rijndael256Key, KeySize.Aes256), settings);
}

/// <summary>
/// <c>Avatar.Password</c>. PasswordEncryptionHelper.HashPassword stores BCrypt, then "r256:" + AES-256-CBC under
/// SHA-256(Rijndael256Key) when the Rijndael layer is enabled, then "qpq:" + AES-256-GCM when the quantum layer is
/// enabled. EncryptValue/DecryptValue apply and remove exactly those two outer layers, so re-encrypting the BCrypt
/// hash with EncryptValue gives the value HashPassword would have stored.
/// </summary>
internal sealed class AvatarPasswordCipher : IFieldCipher
{
    /// <summary>PasswordEncryptionHelper's private prefix for the Rijndael layer (pinned by a unit test).</summary>
    internal const string RijndaelPrefix = "r256:";

    public bool CarriesRijndaelLayer(string stored, EncryptionSettings settings)
        => PasswordEncryptionHelper.UnwrapQuantumLayer(stored, settings).StartsWith(RijndaelPrefix, StringComparison.Ordinal);

    public string? TryDecrypt(string stored, EncryptionSettings settings)
    {
        string inner;
        try
        {
            inner = PasswordEncryptionHelper.DecryptValue(stored, settings);
        }
        catch (Exception cause) when (DecryptionFailures.IsExpected(cause))
        {
            return null;
        }

        // The protected value is a BCrypt hash; anything else is a wrong-key decryption.
        return inner.StartsWith("$2", StringComparison.Ordinal) && Plaintexts.IsWellFormed(inner) ? inner : null;
    }

    public string Encrypt(string plaintext, EncryptionSettings settings) => PasswordEncryptionHelper.EncryptValue(plaintext, settings);
}

internal static class DecryptionFailures
{
    /// <summary>
    /// The failures a decryption under the wrong key, or of a value that is not ciphertext, produces: bad padding or
    /// authentication tag, bad Base64, a blob shorter than its IV or nonce, or a quantum layer without its key.
    /// </summary>
    internal static bool IsExpected(Exception cause) => cause is CryptographicException or FormatException
        or ArgumentException or OverflowException or IndexOutOfRangeException or InvalidOperationException;
}

internal static class Plaintexts
{
    /// <summary>
    /// A decrypted secret is printable text. CBC has no MAC, so a wrong key yields valid padding about once in 256
    /// tries; the bytes it then produces are random, and the UTF-8 decoder turns invalid sequences into U+FFFD.
    /// Requiring printable characters rejects those with overwhelming probability.
    /// </summary>
    internal static bool IsWellFormed(string? plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
            return false;

        foreach (char c in plaintext)
        {
            if (c == '�' || c == '\u007F' || (c < ' ' && c != '\t' && c != '\r' && c != '\n'))
                return false;
        }

        return true;
    }
}

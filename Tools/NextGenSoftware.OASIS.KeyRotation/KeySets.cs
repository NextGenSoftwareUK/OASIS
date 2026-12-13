using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>
/// The OASISDNA.OASIS.Security encryption blocks whose <c>Rijndael256Key</c> this tool rotates. Each block has its
/// own key and protects its own stored fields, so one run rotates one block.
/// </summary>
public enum KeySet
{
    /// <summary>Wallet <c>PrivateKey</c> and <c>SecretRecoveryPhrase</c> (WalletManager, KeyManager).</summary>
    OASISProviderPrivateKeys,

    /// <summary>The "r256:" layer over the BCrypt hash in <c>Avatar.Password</c> (PasswordEncryptionHelper.HashPassword).</summary>
    AvatarPassword
}

/// <summary>A stored field encrypted under one of the <see cref="KeySet"/> keys.</summary>
public enum FieldKind
{
    PrivateKey,
    SecretRecoveryPhrase,
    Password
}

internal static class KeySets
{
    internal static IReadOnlyList<FieldKind> Fields(KeySet set) => set switch
    {
        KeySet.OASISProviderPrivateKeys => new[] { FieldKind.PrivateKey, FieldKind.SecretRecoveryPhrase },
        KeySet.AvatarPassword => new[] { FieldKind.Password },
        _ => throw new ArgumentOutOfRangeException(nameof(set))
    };

    internal static IFieldCipher Cipher(KeySet set) => set switch
    {
        KeySet.OASISProviderPrivateKeys => new ProviderSecretCipher(),
        KeySet.AvatarPassword => new AvatarPasswordCipher(),
        _ => throw new ArgumentOutOfRangeException(nameof(set))
    };

    /// <summary>The DNA block for the key set, or null when the DNA does not define it.</summary>
    internal static EncryptionSettings? Section(OASISDNA dna, KeySet set)
    {
        var security = dna?.OASIS?.Security;
        return set switch
        {
            KeySet.OASISProviderPrivateKeys => security?.OASISProviderPrivateKeys,
            KeySet.AvatarPassword => security?.AvatarPassword,
            _ => throw new ArgumentOutOfRangeException(nameof(set))
        };
    }

    /// <summary>
    /// A copy of the DNA block with <paramref name="rijndael256Key"/> in place of its key. The quantum ("qpq:") layer
    /// settings are kept as configured: rotation changes only the Rijndael key. The Rijndael layer is switched on
    /// because the copy is only used to decrypt or encrypt values that carry it.
    /// </summary>
    internal static EncryptionSettings WithKey(EncryptionSettings section, string rijndael256Key) => new()
    {
        BCryptEncryptionEnabled = section.BCryptEncryptionEnabled,
        Rijndael256EncryptionEnabled = true,
        Rijndael256Key = rijndael256Key,
        QuantumEncryptionEnabled = section.QuantumEncryptionEnabled,
        QuantumEncryptionKey = section.QuantumEncryptionKey,
        AdditionalQueryableKeys = section.AdditionalQueryableKeys?.ToList() ?? new List<string>()
    };
}

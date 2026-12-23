using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>What a stored value is, relative to the old and new keys.</summary>
internal enum ValueState
{
    /// <summary>Null or empty: nothing is stored.</summary>
    Empty,

    /// <summary>Stored without the Rijndael layer (for example a bare BCrypt password hash), so this key does not protect it.</summary>
    NoRijndaelLayer,

    /// <summary>Decrypts under the old key only: to be re-encrypted.</summary>
    OldKey,

    /// <summary>Decrypts under the new key only: already rotated, skipped.</summary>
    NewKey,

    /// <summary>Decrypts under neither key. Never written; the operator must investigate.</summary>
    Unreadable,

    /// <summary>The quantum ("qpq:") layer could not be removed with the DNA's QuantumEncryptionKey.</summary>
    QuantumLayerUnreadable,

    /// <summary>Decrypts to well-formed plaintext under both keys. Never written.</summary>
    Ambiguous
}

internal static class ValueClassifier
{
    internal const string QuantumPrefix = "qpq:";

    /// <summary>
    /// Classifies a stored value. CBC ciphertext carries no key id, so the key is identified by trial decryption under
    /// both keys; a value is rotated only when exactly one key yields well-formed plaintext.
    /// </summary>
    internal static ValueState Classify(IFieldCipher cipher, string? stored, EncryptionSettings oldKey, EncryptionSettings? newKey, out string? plaintext)
    {
        plaintext = null;

        if (string.IsNullOrEmpty(stored))
            return ValueState.Empty;

        try
        {
            if (!cipher.CarriesRijndaelLayer(stored, oldKey))
                return ValueState.NoRijndaelLayer;
        }
        catch (Exception cause) when (DecryptionFailures.IsExpected(cause))
        {
            return ValueState.QuantumLayerUnreadable;
        }

        string? underOld = cipher.TryDecrypt(stored, oldKey);
        string? underNew = newKey == null ? null : cipher.TryDecrypt(stored, newKey);

        if (underOld != null && underNew != null)
            return ValueState.Ambiguous;

        if (underOld != null)
        {
            plaintext = underOld;
            return ValueState.OldKey;
        }

        if (underNew != null)
        {
            plaintext = underNew;
            return ValueState.NewKey;
        }

        return ValueState.Unreadable;
    }

    internal static bool HasQuantumLayer(string? stored) => stored?.StartsWith(QuantumPrefix, StringComparison.Ordinal) == true;
}

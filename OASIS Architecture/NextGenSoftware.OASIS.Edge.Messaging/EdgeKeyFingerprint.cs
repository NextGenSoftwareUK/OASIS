using System;
using System.Linq;
using System.Security.Cryptography;

namespace NextGenSoftware.OASIS.Edge.Messaging;

/// <summary>
/// Safety numbers for device keys, byte-compatible with @oasisomniverse/web4-api/messaging (deviceKeyFingerprint,
/// safetyNumber). People compare them out of band so a key swapped in the WEB4 directory is noticed.
/// </summary>
public static class EdgeKeyFingerprint
{
    /// <summary>SHA-256 of the SPKI bytes; six groups of five digits, each five digest bytes big-endian modulo 100000.</summary>
    public static string ForDevice(string publicKey)
    {
        using var sha = SHA256.Create();
        var digest = sha.ComputeHash(Convert.FromBase64String(publicKey));
        var groups = new string[6];
        for (var g = 0; g < 6; g++)
        {
            ulong value = 0;
            for (var i = 0; i < 5; i++) value = (value << 8) | digest[g * 5 + i];
            groups[g] = (value % 100000).ToString("D5");
        }
        return string.Join(" ", groups);
    }

    /// <summary>Both device fingerprints in ordinal order, so both people see the same 60 digits.</summary>
    public static string SafetyNumber(string myPublicKey, string theirPublicKey) =>
        string.Join(" ", new[] { ForDevice(myPublicKey), ForDevice(theirPublicKey) }.OrderBy(f => f, StringComparer.Ordinal));
}

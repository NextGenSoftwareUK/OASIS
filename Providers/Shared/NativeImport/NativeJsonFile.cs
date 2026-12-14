using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.Providers.Shared.NativeImport;

internal static class NativeJsonFile
{
    internal const int MaximumBytes = 512 * 1024;
    internal const int MaximumRecords = NativeScanQuery.MaximumScan;

    internal static void ValidateSize(string encoded)
    {
        if (encoded.Length > (MaximumBytes + 2) / 3 * 4)
            throw new NativeConnectionRefusedException("The encoded file exceeds the 512 KiB file limit.");
    }

    internal static byte[] Decode(string encoded)
    {
        var bytes = Convert.FromBase64String(encoded);
        if (bytes.Length is 0 or > MaximumBytes)
            throw new InvalidDataException("The file must contain up to 512 KiB of JSON.");
        return bytes;
    }

    internal static string Scope(string identity, byte[] bytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(identity));
        hash.AppendData(bytes);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    internal static int Offset(string? cursor, string scope)
    {
        if (cursor is null)
            return 0;
        if (cursor.Length is < 66 or > 69 || !cursor.StartsWith(scope + ":", StringComparison.Ordinal) ||
            !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
            offset <= 0 || offset >= MaximumRecords)
            throw new ArgumentException("The cursor belongs to a different file selection.");
        return offset;
    }
}

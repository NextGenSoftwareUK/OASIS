#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS;

/// <summary>Both LanceDB transports: one native filtered read of key/value rows.</summary>
internal interface ILanceContentBackend : IKeyValueBackend
{
    /// <summary>Rows matching a LanceDB SQL filter, read from one table version. Exceeding the row budget throws.</summary>
    Task<IReadOnlyDictionary<string, string>> ScanAsync(string filter, int maximumRows, CancellationToken cancellationToken);
}

/// <summary>
/// The content row written beside every current holon record, in the same two-column table and the same native commit:
/// key "~cql1/" + record key, value "cql1|x=SHA-256 of the record|token|token|...|". Tokens are Fn=name,
/// Fd=description and s|i|b + metadata path = value. Text is "h" then "g" and two hex digits per UTF-8 byte; numbers are
/// 64 binary digits with the sign bit flipped, so their text order is their numeric order. No token text can be a
/// LIKE wildcard, a quote or a regular expression operator. The hash exposes a record changed by a writer that did not
/// rewrite its content row.
/// </summary>
public static class LanceDbContent
{
    /// <summary>Outside every "oasis/" prefix, so record listings never return content rows.</summary>
    public const string KeyPrefix = "~cql1/";
    public const int MaximumContentBytes = 128 * 1024;
    private const string HolonPrefix = "oasis/holon/";
    private const string Unindexed = "cql0";

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>True only for a current holon record key.</summary>
    public static bool IsHolonRecord(string key)
        => key.StartsWith(HolonPrefix, StringComparison.Ordinal) && Guid.TryParseExact(key.AsSpan(HolonPrefix.Length), "N", out _);

    public static string Key(string recordKey) => KeyPrefix + recordKey;

    public static bool IsCurrent(string content, string record)
        => content.StartsWith(Header(record), StringComparison.Ordinal);

    /// <summary>The content value for a stored holon record. Content that cannot be indexed exactly is marked so.</summary>
    public static string Content(string record)
    {
        try
        {
            using var document = JsonDocument.Parse(record);
            var root = document.RootElement;
            var content = new StringBuilder(Header(record));
            if (root.TryGetProperty("Name", out var name) && name.ValueKind == JsonValueKind.String)
                content.Append("Fn=").Append(Text(name.GetString()!)).Append('|');
            if (root.TryGetProperty("Description", out var description) && description.ValueKind == JsonValueKind.String)
                content.Append("Fd=").Append(Text(description.GetString()!)).Append('|');
            foreach (var scalar in CqlMetadataScalars.Read(root))
            {
                var path = Path(scalar.Path);
                if (scalar.Value is string text) content.Append('s').Append(path).Append('=').Append(Text(text));
                else if (scalar.Value is long number) content.Append('i').Append(path).Append('=').Append(Number(number));
                else content.Append('b').Append(path).Append('=').Append((bool)scalar.Value ? '1' : '0');
                content.Append('|');
                if (content.Length > MaximumContentBytes) return Unindexed;
            }
            // Every character written above is ASCII, so the length is the byte count.
            return content.Length > MaximumContentBytes ? Unindexed : content.ToString();
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException)
        {
            return Unindexed;
        }
    }

    internal static string Path(IEnumerable<string> segments)
        => CqlMetadataScalars.EncodePath(segments).Replace('_', '.');

    internal static string Bytes(string value)
    {
        var bytes = StrictUtf8.GetBytes(value);
        var builder = new StringBuilder(bytes.Length * 3);
        foreach (var item in bytes) builder.Append('g').Append(item.ToString("X2"));
        return builder.ToString();
    }

    internal static string Text(string value) => "h" + Bytes(value);

    internal static string Number(long value) => Convert.ToString(value ^ long.MinValue, 2).PadLeft(64, '0');

    private static string Header(string record)
        => "cql1|x=" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(record))) + "|";
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>One MetaData scalar of a stored holon record: its path and a <see cref="string"/>, <see cref="long"/> or
/// <see cref="bool"/> value.</summary>
public readonly record struct CqlMetadataScalar(IReadOnlyList<string> Path, object Value);

/// <summary>The typed MetaData values a provider writes beside an opaque stored record so that its own query language
/// can filter them.</summary>
public static class CqlMetadataScalars
{
    /// <summary>Every text, true/false and integral Int64 value under the record's MetaData object, including nested
    /// objects. Fractions, nulls and arrays are left out: no admitted CQL metadata comparison can match them.</summary>
    public static IEnumerable<CqlMetadataScalar> Read(JsonElement record)
    {
        if (record.ValueKind != JsonValueKind.Object || !record.TryGetProperty("MetaData", out var metadata)
            || metadata.ValueKind != JsonValueKind.Object) return Array.Empty<CqlMetadataScalar>();
        var found = new List<CqlMetadataScalar>();
        var path = new List<string>();
        void Walk(JsonElement owner)
        {
            foreach (var property in owner.EnumerateObject())
            {
                path.Add(property.Name);
                var value = property.Value;
                switch (value.ValueKind)
                {
                    case JsonValueKind.Object: Walk(value); break;
                    case JsonValueKind.String: found.Add(new(path.ToArray(), value.GetString()!)); break;
                    case JsonValueKind.True:
                    case JsonValueKind.False: found.Add(new(path.ToArray(), value.GetBoolean())); break;
                    case JsonValueKind.Number:
                        if (value.TryGetDecimal(out var number) && number == decimal.Truncate(number)
                            && number >= long.MinValue && number <= long.MaxValue) found.Add(new(path.ToArray(), (long)number));
                        break;
                }
                path.RemoveAt(path.Count - 1);
            }
        }
        Walk(metadata);
        return found;
    }

    /// <summary>A path as letters, digits and underscores only (each key's UTF-8 bytes in hex), so any key is a safe
    /// identifier in a query language.</summary>
    public static string EncodePath(IEnumerable<string> segments)
        => string.Join("_", segments.Select(segment => Convert.ToHexString(Encoding.UTF8.GetBytes(segment))));
}

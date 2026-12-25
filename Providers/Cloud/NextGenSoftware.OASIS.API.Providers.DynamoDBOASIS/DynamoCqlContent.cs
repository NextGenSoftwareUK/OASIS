using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using Amazon.DynamoDBv2.Model;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS;

/// <summary>Typed CQL content attributes derived from a holon item's canonical <c>data_json</c>, written on every
/// holon write path so PartiQL filters can evaluate them natively: cql_name/cql_description (present only for string
/// values), their code-point reversals for EndsWith through begins_with, one typed attribute per MetaData scalar (see
/// <see cref="MetadataAttribute"/>), and cql_version.</summary>
public static class DynamoCqlContent
{
    /// <summary>2 added the MetaData attributes; items below it refuse content queries until re-saved.</summary>
    public const int Version = 2;

    public const string TextPrefix = "cql_s_", ReversedPrefix = "cql_r_", NumberPrefix = "cql_n_", BooleanPrefix = "cql_b_";

    /// <summary>The attribute holding one MetaData path for one scalar type. Keys are hex-encoded so any key is a
    /// safe PartiQL identifier, and each type has its own name so typed comparisons never cross domains.</summary>
    public static string MetadataAttribute(string prefix, IEnumerable<string> segments)
        => prefix + string.Join("_", segments.Select(segment => Convert.ToHexString(Encoding.UTF8.GetBytes(segment))));

    /// <summary>Replace the item's CQL attributes with those derived from its <c>data_json</c>.</summary>
    public static void Apply(Dictionary<string, AttributeValue> item)
    {
        foreach (var name in new[] { "cql_name", "cql_name_rev", "cql_description", "cql_description_rev" }) item.Remove(name);
        foreach (var name in item.Keys.Where(key => key.StartsWith(TextPrefix, StringComparison.Ordinal) || key.StartsWith(ReversedPrefix, StringComparison.Ordinal)
            || key.StartsWith(NumberPrefix, StringComparison.Ordinal) || key.StartsWith(BooleanPrefix, StringComparison.Ordinal)).ToArray()) item.Remove(name);
        using var document = JsonDocument.Parse(item["data_json"].S);
        void Field(string property, string attribute)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty(property, out var value)
                || value.ValueKind != JsonValueKind.String) return;
            var text = value.GetString()!;
            item[attribute] = new AttributeValue { S = text };
            item[attribute + "_rev"] = new AttributeValue { S = Reverse(text) };
        }
        Field("Name", "cql_name");
        Field("Description", "cql_description");
        var path = new List<string>();
        void Metadata(JsonElement owner)
        {
            foreach (var property in owner.EnumerateObject())
            {
                path.Add(property.Name);
                var value = property.Value;
                switch (value.ValueKind)
                {
                    case JsonValueKind.Object: Metadata(value); break;
                    case JsonValueKind.String:
                        var text = value.GetString()!;
                        item[MetadataAttribute(TextPrefix, path)] = new AttributeValue { S = text };
                        item[MetadataAttribute(ReversedPrefix, path)] = new AttributeValue { S = Reverse(text) };
                        break;
                    case JsonValueKind.Number:
                        // Only an integral number within Int64 can match a long comparison.
                        if (value.TryGetDecimal(out var number) && number == decimal.Truncate(number) && number >= long.MinValue && number <= long.MaxValue)
                            item[MetadataAttribute(NumberPrefix, path)] = new AttributeValue { N = ((long)number).ToString(System.Globalization.CultureInfo.InvariantCulture) };
                        break;
                    case JsonValueKind.True:
                    case JsonValueKind.False:
                        item[MetadataAttribute(BooleanPrefix, path)] = new AttributeValue { BOOL = value.GetBoolean(), IsBOOLSet = true };
                        break;
                }
                path.RemoveAt(path.Count - 1);
            }
        }
        if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("MetaData", out var metadata)
            && metadata.ValueKind == JsonValueKind.Object) Metadata(metadata);
        item["cql_version"] = new AttributeValue { N = Version.ToString(System.Globalization.CultureInfo.InvariantCulture) };
    }

    /// <summary>Reverse by Unicode scalar values; a lone surrogate has no reversible form.</summary>
    public static string Reverse(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes().Reverse()) builder.Append(rune.ToString());
        if (builder.Length != value.Length) throw new ArgumentException("Strings with unpaired surrogates have no reversible form.");
        return builder.ToString();
    }
}

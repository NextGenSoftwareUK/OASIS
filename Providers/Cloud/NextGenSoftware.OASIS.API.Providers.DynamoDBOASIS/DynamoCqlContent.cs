using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using Amazon.DynamoDBv2.Model;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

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
        => prefix + CqlMetadataScalars.EncodePath(segments);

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
        foreach (var (path, value) in CqlMetadataScalars.Read(document.RootElement))
            switch (value)
            {
                case string text:
                    item[MetadataAttribute(TextPrefix, path)] = new AttributeValue { S = text };
                    item[MetadataAttribute(ReversedPrefix, path)] = new AttributeValue { S = Reverse(text) };
                    break;
                case long number:
                    item[MetadataAttribute(NumberPrefix, path)] = new AttributeValue { N = number.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                    break;
                case bool flag:
                    item[MetadataAttribute(BooleanPrefix, path)] = new AttributeValue { BOOL = flag, IsBOOLSet = true };
                    break;
            }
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

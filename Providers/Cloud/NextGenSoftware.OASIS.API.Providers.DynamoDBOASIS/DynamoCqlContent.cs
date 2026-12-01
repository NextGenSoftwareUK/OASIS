using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using Amazon.DynamoDBv2.Model;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS;

/// <summary>Typed CQL content attributes derived from a holon item's canonical <c>data_json</c>, written on every
/// holon write path so PartiQL filters can evaluate them natively: cql_name/cql_description (present only for string
/// values), their code-point reversals for EndsWith through begins_with, and cql_version.</summary>
public static class DynamoCqlContent
{
    public const int Version = 1;

    /// <summary>Replace the item's CQL attributes with those derived from its <c>data_json</c>.</summary>
    public static void Apply(Dictionary<string, AttributeValue> item)
    {
        foreach (var name in new[] { "cql_name", "cql_name_rev", "cql_description", "cql_description_rev" }) item.Remove(name);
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

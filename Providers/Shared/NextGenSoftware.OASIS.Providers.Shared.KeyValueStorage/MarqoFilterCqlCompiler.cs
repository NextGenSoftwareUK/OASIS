using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>
/// COSMIC CQL breadth over Marqo documents. Marqo string filters are case-insensitive and token based (probe run
/// 49125897805), so strings are matched on lowercase UTF-16 hex tokens written beside the record: <c>nh</c>/<c>dh</c> (whole
/// Name/Description), <c>np</c>/<c>dp</c> (hex of every prefix up to <see cref="MaximumPrefixChars"/> chars, so StartsWith is
/// exact), <c>mh_key</c> (metadata string). Longs (<c>ml_key</c>) and booleans (<c>mb_key</c>) are typed fields, whose filters
/// are exact. <c>i</c> is the record id, <c>h:1</c> marks a mirrored holon, <c>q:0</c> flags data that cannot be filtered exactly.
/// </summary>
public static class MarqoFilterCqlCompiler
{
    public const int MaximumPrefixChars = 32;
    public const long MaximumExactLong = 1L << 53;
    private static readonly CosmicQueryComparisonOperator[] EqualityOnly = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual,
        CosmicQueryComparisonOperator.GreaterThan, CosmicQueryComparisonOperator.GreaterThanOrEqual, CosmicQueryComparisonOperator.LessThan, CosmicQueryComparisonOperator.LessThanOrEqual };
    private static readonly Regex Label = new("^[A-Za-z][A-Za-z0-9]*$", RegexOptions.CultureInvariant);
    private static readonly Regex HolonKey = new("(^|/)holon/[0-9a-f]{32}$", RegexOptions.CultureInvariant);

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or | CosmicQueryFeatures.Not |
        CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.Ordering,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), EqualityOnly, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), EqualityOnly, new[] { CosmicQueryStringOperator.StartsWith }, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), EqualityOnly, new[] { CosmicQueryStringOperator.StartsWith }, supportsOrdering: true)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), EqualityOnly),
            new CosmicQueryMetadataCapability(typeof(long), AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool), EqualityOnly)
        });

    public static string Hex(string value) => "x" + string.Concat(value.Select(c => ((int)c).ToString("x4", CultureInfo.InvariantCulture)));

    /// <summary>The flat, filterable fields for a stored holon JSON document (empty for other record kinds).</summary>
    public static JsonObject MirrorFields(string key, string json)
    {
        var fields = new JsonObject();
        if (!HolonKey.IsMatch(key)) return fields;
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return fields;
        fields["h"] = 1;
        fields["i"] = "x" + key[^32..];
        var unrepresentable = false;
        void Text(string property, string whole, string prefix)
        {
            if (!root.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String) return;
            var text = value.GetString()!;
            fields[whole] = Hex(text);
            var prefixes = new JsonArray();
            for (var length = 1; length <= Math.Min(text.Length, MaximumPrefixChars); length++) prefixes.Add(Hex(text[..length]));
            if (prefixes.Count > 0) fields[prefix] = prefixes;
        }
        Text("Name", "nh", "np");
        Text("Description", "dh", "dp");
        if (root.TryGetProperty("MetaData", out var meta) && meta.ValueKind == JsonValueKind.Object)
            foreach (var property in meta.EnumerateObject().Where(p => Label.IsMatch(p.Name)))
                switch (property.Value.ValueKind)
                {
                    case JsonValueKind.String: fields["mh_" + property.Name] = Hex(property.Value.GetString()!); break;
                    case JsonValueKind.True or JsonValueKind.False: fields["mb_" + property.Name] = property.Value.GetBoolean(); break;
                    case JsonValueKind.Number when property.Value.TryGetInt64(out var number):
                        if (Math.Abs(number) > MaximumExactLong) unrepresentable = true; else fields["ml_" + property.Name] = number;
                        break;
                }
        if (unrepresentable) fields["q"] = 0;
        return fields;
    }

    /// <summary>The Marqo filter (null when it selects every mirrored holon) for the query's business predicates.</summary>
    public static OASISResult<string> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<string> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (query.ReadAccess?.Authority != authority) return Error("CQL_ACCESS_INVALID", "An explicit authorized catalogue is required.");
        try
        {
            string Name(CosmicQueryPath path, string family)
            {
                if (!path.IsMetadata) return path.Segments.Single() switch { "Name" => family == "p" ? "np" : "nh", "Description" => family == "p" ? "dp" : "dh", _ => throw new ArgumentException("Unknown field.") };
                if (path.Segments.Count != 1 || !Label.IsMatch(path.Segments[0])) throw new ArgumentException("A metadata key is not admitted.");
                return family switch { "l" => "ml_", "b" => "mb_", _ => "mh_" } + path.Segments[0];
            }
            string Exact(long value) => value.ToString(CultureInfo.InvariantCulture);
            long Bounded(long value) => Math.Abs(value) <= MaximumExactLong ? value : throw new ArgumentException("A long literal beyond 2^53 is not admitted.");
            string Predicate(CosmicQueryPredicate predicate)
            {
                switch (predicate)
                {
                    case CosmicQueryBoolean boolean: return boolean.Value ? "h:1" : "h:2";
                    case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                    case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                    case CosmicQueryComparison c when c.Literal.Kind == CosmicQueryScalarKind.Null: throw new ArgumentException("Null literals are not admitted.");
                    case CosmicQueryComparison c when !c.Path.IsMetadata && c.Path.Segments.Single() == "Id":
                    {
                        var equal = "i:(x" + ((Guid)c.Literal.Value).ToString("N") + ")";
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + equal + ")" : equal;
                    }
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(string):
                    {
                        var equal = Name(c.Path, "h") + ":(" + Hex((string)c.Literal.Value) + ")";
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + equal + ")" : equal;
                    }
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(bool):
                        return Name(c.Path, "b") + ":" + (((bool)c.Literal.Value) == (c.Operator == CosmicQueryComparisonOperator.Equal) ? "true" : "false");
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(long):
                    {
                        var field = Name(c.Path, "l");
                        var value = Bounded((long)c.Literal.Value);
                        return c.Operator switch {
                            CosmicQueryComparisonOperator.Equal => field + ":" + Exact(value),
                            CosmicQueryComparisonOperator.NotEqual => "(" + field + ":[* TO " + Exact(value - 1) + "] OR " + field + ":[" + Exact(value + 1) + " TO *])",
                            CosmicQueryComparisonOperator.GreaterThan => field + ":[" + Exact(value + 1) + " TO *]",
                            CosmicQueryComparisonOperator.GreaterThanOrEqual => field + ":[" + Exact(value) + " TO *]",
                            CosmicQueryComparisonOperator.LessThan => field + ":[* TO " + Exact(value - 1) + "]",
                            CosmicQueryComparisonOperator.LessThanOrEqual => field + ":[* TO " + Exact(value) + "]",
                            _ => throw new ArgumentException("Unknown CQL comparison operator.") };
                    }
                    case CosmicQueryStringMatch m when !m.Path.IsMetadata && m.Operator == CosmicQueryStringOperator.StartsWith:
                        if (m.Value.Length is 0 or > MaximumPrefixChars) throw new ArgumentException("A prefix of 1 to " + MaximumPrefixChars + " characters is required.");
                        return Name(m.Path, "p") + ":(" + Hex(m.Value) + ")";
                    case CosmicQueryMembership m when !m.Path.IsMetadata && m.Path.Segments.Single() == "Id":
                        return m.Values.Count == 0 ? "h:2" : "(" + string.Join(" OR ", m.Values.Select(value => "i:(x" + ((Guid)value.Value).ToString("N") + ")")) + ")";
                    default: throw new ArgumentException("Only admitted Marqo filter predicates are supported.");
                }
            }
            var parts = query.BusinessPredicates.Select(Predicate).ToArray();
            return new(parts.Length == 0 ? "h:1" : "h:1 AND " + string.Join(" AND ", parts));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MilvusOASIS;

/// <summary>
/// Identity selections use the shared bounded-key algebra. Content selections compile to one Milvus filter over a
/// nullable JSON field ("cql") written beside every holon document:
/// { "v": 1, "t": [present keys], "Fn": name, "Fd": description, "s|i|b" + encoded metadata path: value }.
/// Text is stored as "h" followed by "g" + two hex digits per UTF-8 byte, so equality, prefix, suffix and contains are
/// ordinal and no operand character can act as a LIKE wildcard or need escaping. NOT is pushed down to the leaves and
/// every negated leaf tests presence explicitly, so the result never depends on how Milvus treats a missing JSON key.
/// Ordering is not available in a Milvus query and is refused.
/// </summary>
public static class MilvusCqlCompiler
{
    public const string ContentField = "cql";
    public const int ContentVersion = 1;
    /// <summary>A Milvus JSON value is limited to 65,536 bytes; larger content is marked unindexed.</summary>
    public const int MaximumContentBytes = 60000;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>()),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality, AllStringOperations),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality, AllStringOperations)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator))),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.MilvusOASIS);

    /// <summary>The filter for the business predicates; the caller restricts it to the authorized identities.</summary>
    public static OASISResult<string> CompileFilter<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<string> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.MilvusOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit Milvus-authorized catalogue is required.");
        try
        {
            var parts = query.BusinessPredicates.Select(predicate => Predicate(predicate, false)).ToArray();
            return new OASISResult<string>(parts.Length == 0 ? Constant(true) : string.Join(" and ", parts));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }

    /// <summary>The "cql" value for a stored holon document.</summary>
    public static JsonObject Content(string documentJson)
    {
        using var document = JsonDocument.Parse(documentJson);
        var content = new JsonObject { ["v"] = ContentVersion };
        var present = new JsonArray();
        void Add(string key, JsonNode value)
        {
            content[key] = value;
            present.Add((JsonNode)JsonValue.Create(key));
        }
        if (document.RootElement.TryGetProperty("Name", out var name) && name.ValueKind == JsonValueKind.String)
            Add("Fn", JsonValue.Create(Encode(name.GetString())));
        if (document.RootElement.TryGetProperty("Description", out var description) && description.ValueKind == JsonValueKind.String)
            Add("Fd", JsonValue.Create(Encode(description.GetString())));
        foreach (var scalar in CqlMetadataScalars.Read(document.RootElement))
        {
            var path = CqlMetadataScalars.EncodePath(scalar.Path);
            if (scalar.Value is string text) Add("s" + path, JsonValue.Create(Encode(text)));
            else if (scalar.Value is long number) Add("i" + path, JsonValue.Create(number));
            else Add("b" + path, JsonValue.Create((bool)scalar.Value));
        }
        content["t"] = present;
        return Encoding.UTF8.GetByteCount(content.ToJsonString()) > MaximumContentBytes
            ? new JsonObject { ["v"] = 0 }
            : content;
    }

    private static string Encode(string value) => "h" + Bytes(value);

    private static string Bytes(string value)
    {
        var bytes = StrictUtf8.GetBytes(value);
        var builder = new StringBuilder(bytes.Length * 3);
        foreach (var item in bytes) builder.Append('g').Append(item.ToString("X2"));
        return builder.ToString();
    }

    // The primary key is never empty, so these are the two constants.
    private static string Constant(bool value) => value ? "id != \"\"" : "id == \"\"";

    private static string Value(string key) => ContentField + "[\"" + key + "\"]";

    private static string Present(string key) => "json_contains(" + ContentField + "[\"t\"], \"" + key + "\")";

    private static string Absent(string key) => "not " + Present(key);

    private static string Quote(Guid id) => "\"" + id.ToString("D") + "\"";

    private static string Key(CosmicQueryPath path, Type type)
    {
        if (path.IsMetadata)
            return (type == typeof(string) ? "s" : type == typeof(long) ? "i" : "b") + CqlMetadataScalars.EncodePath(path.Segments);
        return path.Segments.Single() switch
        {
            "Name" => "Fn",
            "Description" => "Fd",
            _ => throw new ArgumentException("Milvus CQL field is not admitted.")
        };
    }

    private static string Predicate(CosmicQueryPredicate predicate, bool negate)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean:
                return Constant(boolean.Value != negate);
            case CosmicQueryLogical logical:
                return "(" + Predicate(logical.Left, negate) + (logical.IsAnd != negate ? " and " : " or ") + Predicate(logical.Right, negate) + ")";
            case CosmicQueryNot not:
                return Predicate(not.Operand, !negate);
            case CosmicQueryComparison comparison:
                return Comparison(comparison, negate);
            case CosmicQueryStringMatch match:
                var key = Key(match.Path, typeof(string));
                var operand = Bytes(match.Value);
                var pattern = operand.Length == 0 ? "h%"
                    : match.Operator == CosmicQueryStringOperator.StartsWith ? "h" + operand + "%"
                    : match.Operator == CosmicQueryStringOperator.EndsWith ? "%" + operand
                    : "%" + operand + "%";
                var like = Value(key) + " like \"" + pattern + "\"";
                return negate ? "(" + Absent(key) + " or not (" + like + "))" : "(" + like + ")";
            case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                if (membership.Values.Count == 0) return Constant(negate);
                var ids = "[" + string.Join(",", membership.Values.Select(value => Quote((Guid)value.Value))) + "]";
                return negate ? "(id not in " + ids + ")" : "(id in " + ids + ")";
            default:
                throw new ArgumentException("Only admitted Milvus native predicates are supported.");
        }
    }

    private static string Comparison(CosmicQueryComparison comparison, bool negate)
    {
        var literal = comparison.Literal.Value;
        if (comparison.Literal.Kind == CosmicQueryScalarKind.Null)
            throw new ArgumentException("Milvus CQL null literals are not admitted.");
        var operation = comparison.Operator;
        var equality = operation == CosmicQueryComparisonOperator.Equal || operation == CosmicQueryComparisonOperator.NotEqual;
        if (!comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id")
        {
            if (!equality || literal is not Guid id) throw new ArgumentException("Milvus CQL identities support equality only.");
            return "(id " + ((operation == CosmicQueryComparisonOperator.Equal) != negate ? "==" : "!=") + " " + Quote(id) + ")";
        }

        string key, operand;
        if (literal is string text) { key = Key(comparison.Path, typeof(string)); operand = "\"" + Encode(text) + "\""; }
        else if (comparison.Path.IsMetadata && literal is long number)
        {
            // The expression grammar reads the minus sign separately, so this magnitude cannot be written.
            if (number == long.MinValue) throw new ArgumentException("Milvus CQL cannot express the minimum Int64 literal.");
            key = Key(comparison.Path, typeof(long));
            operand = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        else if (comparison.Path.IsMetadata && literal is bool flag) { key = Key(comparison.Path, typeof(bool)); operand = flag ? "true" : "false"; }
        else throw new ArgumentException("Milvus CQL literal type is not admitted.");
        if (!equality && literal is not long) throw new ArgumentException("Milvus CQL orders numbers only.");

        string Leaf(string symbol) => Value(key) + " " + symbol + " " + operand;

        if (operation == CosmicQueryComparisonOperator.NotEqual && literal is string)
            // Text inequality is the complement of equality, including a null or absent value.
            return negate ? "(" + Leaf("==") + ")" : "(" + Absent(key) + " or " + Leaf("!=") + ")";

        var (positive, opposite) = operation switch
        {
            CosmicQueryComparisonOperator.Equal => ("==", "!="),
            CosmicQueryComparisonOperator.NotEqual => ("!=", "=="),
            CosmicQueryComparisonOperator.GreaterThan => (">", "<="),
            CosmicQueryComparisonOperator.GreaterThanOrEqual => (">=", "<"),
            CosmicQueryComparisonOperator.LessThan => ("<", ">="),
            CosmicQueryComparisonOperator.LessThanOrEqual => ("<=", ">"),
            _ => throw new ArgumentException("Milvus CQL comparison is not admitted.")
        };
        // A comparison requires a value of its type; its negation is the complement, including absent values.
        return negate ? "(" + Absent(key) + " or " + Leaf(opposite) + ")" : "(" + Present(key) + " and " + Leaf(positive) + ")";
    }
}

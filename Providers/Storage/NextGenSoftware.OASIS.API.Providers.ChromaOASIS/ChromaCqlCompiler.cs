#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.ChromaOASIS;

/// <summary>Compile admitted CQL to one Chroma <c>where</c> filter over metadata mirrored beside every holon record.
/// <para>
/// Chroma's upsert merges metadata keys, so a key per MetaData path would keep stale values after an update. All typed
/// MetaData therefore lives in one string array, which an upsert replaces whole: <c>s:path=text</c>, <c>n:path=number</c>
/// and <c>b:path=true</c>, plus <c>n:path</c> and <c>b:path</c> to record that a number or boolean is present. Paths are
/// hex encoded, so the first <c>=</c> ends the path. Numbers are compared as their exact Int64 text, never as floats.
/// </para>
/// <para>
/// Chroma's <c>$ne</c>, <c>$nin</c> and <c>$not_contains</c> also match records without the key, and it has no NOT
/// operator, so negation is pushed down to the comparisons. Contains/StartsWith/EndsWith, ordering and range
/// comparisons are refused. Nothing is evaluated in managed code.
/// </para></summary>
public static class ChromaCqlCompiler
{
    /// <summary>Holds the content-field version and whether the holon is live.</summary>
    public const string StateField = "cql_state";
    public const string LiveState = "live1";
    public const string DeletedState = "deleted1";
    public const string NameField = "cql_name";
    public const string DescriptionField = "cql_description";
    public const string MetadataField = "cql_meta";
    private const string IdField = "oasis_id";

    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality),
            new CosmicQueryMetadataCapability(typeof(long), Equality),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    /// <summary>Bounded identity selection, also used to derive the authorized catalogue.</summary>
    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.ChromaOASIS);

    /// <summary>The content fields of one stored holon record. A null value removes a previously written key.</summary>
    public static Dictionary<string, object?> ContentMetadata(string json)
    {
        using var document = JsonDocument.Parse(json);
        var record = document.RootElement;
        string? Text(string property) => record.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
        var tokens = new List<string>();
        foreach (var scalar in CqlMetadataScalars.Read(record))
        {
            var path = CqlMetadataScalars.EncodePath(scalar.Path);
            if (scalar.Value is string text) tokens.Add(Token("s", path, text));
            else if (scalar.Value is long number)
            {
                tokens.Add("n:" + path);
                tokens.Add(Token("n", path, number.ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                tokens.Add("b:" + path);
                tokens.Add(Token("b", path, (bool)scalar.Value ? "true" : "false"));
            }
        }
        var deleted = record.TryGetProperty("IsDeleted", out var flag) && flag.ValueKind == JsonValueKind.True;
        return new Dictionary<string, object?>
        {
            [StateField] = deleted ? DeletedState : LiveState,
            [NameField] = Text("Name"),
            [DescriptionField] = Text("Description"),
            // Chroma refuses empty arrays.
            [MetadataField] = tokens.Count == 0 ? null : tokens.ToArray()
        };
    }

    private static string Token(string type, string path, string value) => type + ":" + path + "=" + value;

    /// <summary>Matches records written before the content fields, because <c>$nin</c> includes a missing key.</summary>
    public static JsonObject CompileUnindexedFilter()
        => Field(StateField, "$nin", new JsonArray(JsonValue.Create(LiveState), JsonValue.Create(DeletedState)));

    /// <summary>The native filter: live rows and business predicates. The catalogue travels as the request's ids.</summary>
    public static OASISResult<JsonObject> CompileFilter<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<JsonObject> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.ChromaOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit Chroma-authorized catalogue is required.");
        try
        {
            var clauses = new List<JsonNode> { Field(StateField, "$eq", JsonValue.Create(LiveState)!) };
            foreach (var predicate in query.BusinessPredicates) clauses.Add(Predicate(predicate, false));
            return new(clauses.Count == 1 ? (JsonObject)clauses[0] : new JsonObject { ["$and"] = new JsonArray(clauses.ToArray()) });
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }

    private static JsonObject Field(string key, string operation, JsonNode value)
        => new() { [key] = new JsonObject { [operation] = value } };

    private static JsonObject Pair(bool and, JsonNode left, JsonNode right)
        => new() { [and ? "$and" : "$or"] = new JsonArray(left, right) };

    // Every record has a non-empty oasis_id.
    private static JsonObject Constant(bool value) => Field(IdField, value ? "$ne" : "$eq", JsonValue.Create("")!);

    private static JsonObject Has(string token, bool negate)
        => Field(MetadataField, negate ? "$not_contains" : "$contains", JsonValue.Create(token)!);

    private static JsonObject Predicate(CosmicQueryPredicate predicate, bool negate)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean:
                return Constant(boolean.Value != negate);
            case CosmicQueryLogical logical:
                return Pair(logical.IsAnd != negate, Predicate(logical.Left, negate), Predicate(logical.Right, negate));
            case CosmicQueryNot inversion:
                return Predicate(inversion.Operand, !negate);
            case CosmicQueryComparison comparison:
                return Comparison(comparison, negate);
            case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                var ids = membership.Values.Select(value => (JsonNode?)JsonValue.Create(((Guid)value.Value).ToString("D"))).ToArray();
                // Chroma refuses an empty $in list.
                return ids.Length == 0 ? Constant(negate) : Field(IdField, negate ? "$nin" : "$in", new JsonArray(ids));
            default:
                throw new ArgumentException("Only admitted Chroma native predicates are supported.");
        }
    }

    private static JsonObject Comparison(CosmicQueryComparison comparison, bool negate)
    {
        if (comparison.Literal.Kind == CosmicQueryScalarKind.Null)
            throw new ArgumentException("Chroma CQL null literals are not admitted.");
        var notEqual = comparison.Operator == CosmicQueryComparisonOperator.NotEqual;
        if (!notEqual && comparison.Operator != CosmicQueryComparisonOperator.Equal)
            throw new ArgumentException("Chroma CQL admits equality and inequality only.");
        object literal = comparison.Literal.Value;
        if (comparison.Path.IsMetadata)
        {
            var path = CqlMetadataScalars.EncodePath(comparison.Path.Segments);
            string type, value;
            switch (literal)
            {
                // Text != is the complement of equality, including absent values.
                case string text: return Has(Token("s", path, text), notEqual != negate);
                case long number: type = "n"; value = number.ToString(CultureInfo.InvariantCulture); break;
                case bool flag: type = "b"; value = flag ? "true" : "false"; break;
                default: throw new ArgumentException("Only text, whole-number and boolean literals are admitted by Chroma CQL.");
            }
            var equal = Token(type, path, value);
            if (!notEqual) return Has(equal, negate);
            // Number and boolean != need a value of that type; the negation is its exact complement.
            var present = type + ":" + path;
            return Pair(!negate, Has(present, negate), Has(equal, !negate));
        }
        var (key, operand) = comparison.Path.Segments.Single() switch
        {
            "Id" => (IdField, ((Guid)literal).ToString("D")),
            "Name" => (NameField, (string)literal),
            "Description" => (DescriptionField, (string)literal),
            _ => throw new ArgumentException("Chroma CQL field is not admitted.")
        };
        return Field(key, notEqual != negate ? "$ne" : "$eq", JsonValue.Create(operand)!);
    }
}

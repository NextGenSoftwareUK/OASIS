using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS;

/// <summary>Compile admitted CQL to one Qdrant payload filter over the authorized catalogue.
/// Name, Description and typed metadata are payload fields written with every holon, and are filtered without
/// payload indexes (keyword equality is exact and case-sensitive). Contains/StartsWith/EndsWith are refused because
/// Qdrant's documentation does not promise an exact case-sensitive text match without a full-text index, and
/// ordering and range comparisons are refused because Qdrant compares ranges as 64-bit floats and cannot order by
/// text. Nothing is evaluated in managed code.</summary>
public static class QdrantCqlCompiler
{
    /// <summary>Version of the CQL content fields written beside data_json.</summary>
    public const int ContentVersion = 1;
    public const string VersionField = "cql_content_version";
    public const string NameField = "cql_name";
    public const string DescriptionField = "cql_description";
    public const string MetadataField = "cql_meta";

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
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.QdrantOASIS);

    /// <summary>The content fields of one stored holon record (its camel-cased data_json).</summary>
    public static Dictionary<string, object?> ContentPayload(string dataJson)
    {
        using var document = JsonDocument.Parse(dataJson);
        var record = document.RootElement;
        string? Text(string property) => record.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
        var text = new Dictionary<string, object>();
        var number = new Dictionary<string, object>();
        var flag = new Dictionary<string, object>();
        if (record.TryGetProperty("metaData", out var metadata))
        {
            // The shared scalar reader expects the canonical property name.
            using var canonical = JsonDocument.Parse("{\"MetaData\":" + metadata.GetRawText() + "}");
            foreach (var scalar in CqlMetadataScalars.Read(canonical.RootElement))
            {
                var bucket = scalar.Value is string ? text : scalar.Value is long ? number : flag;
                bucket[MetadataKey(scalar.Path)] = scalar.Value;
            }
        }
        return new Dictionary<string, object?>
        {
            [VersionField] = ContentVersion,
            [NameField] = Text("name"),
            [DescriptionField] = Text("description"),
            [MetadataField] = new Dictionary<string, object> { ["s"] = text, ["n"] = number, ["b"] = flag }
        };
    }

    // The prefix keeps an empty metadata name a valid Qdrant JSON path segment.
    private static string MetadataKey(IEnumerable<string> segments) => "m" + CqlMetadataScalars.EncodePath(segments);

    /// <summary>Counts catalogue points that were written before the content fields.</summary>
    public static JsonObject CompileReadinessCount(IReadOnlyCollection<Guid> catalogue) => new()
    {
        ["filter"] = new JsonObject
        {
            ["must"] = new JsonArray(Identities(catalogue)),
            ["must_not"] = new JsonArray(Match(VersionField, JsonValue.Create(ContentVersion)!))
        },
        ["exact"] = true
    };

    /// <summary>The native filter: catalogue, live rows and business predicates.</summary>
    public static OASISResult<JsonObject> CompileFilter<T>(CosmicQuery<T> query, ProviderType authority, IReadOnlyCollection<Guid> catalogue) where T : IHolon
    {
        OASISResult<JsonObject> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null || catalogue == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query and catalogue are required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.QdrantOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit Qdrant-authorized catalogue is required.");
        try
        {
            var must = new JsonArray(Identities(catalogue), Match("is_deleted", JsonValue.Create(false)!));
            foreach (var predicate in query.BusinessPredicates) must.Add(Predicate(predicate));
            return new(new JsonObject { ["must"] = must });
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }

    private static JsonObject Identities(IEnumerable<Guid> ids)
        => new() { ["has_id"] = new JsonArray(ids.Select(id => (JsonNode)JsonValue.Create(id.ToString("D"))!).ToArray()) };

    private static JsonObject Match(string key, JsonNode value)
        => new() { ["key"] = key, ["match"] = new JsonObject { ["value"] = value } };

    private static JsonObject Always() => new() { ["must"] = new JsonArray() };

    // must_not also matches points where the field is absent, which is the CLR complement.
    private static JsonObject Not(JsonNode inner) => new() { ["must_not"] = new JsonArray(inner) };

    private static JsonNode Scalar(object value) => value switch
    {
        string text => JsonValue.Create(text)!,
        long number => JsonValue.Create(number)!,
        bool flag => JsonValue.Create(flag)!,
        _ => throw new ArgumentException("Only text, whole-number and boolean literals are admitted by Qdrant CQL.")
    };

    private static JsonNode Predicate(CosmicQueryPredicate predicate)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean:
                return boolean.Value ? Always() : Not(Always());
            case CosmicQueryLogical logical when logical.IsAnd:
                return new JsonObject { ["must"] = new JsonArray(Predicate(logical.Left), Predicate(logical.Right)) };
            case CosmicQueryLogical logical:
                return new JsonObject { ["should"] = new JsonArray(Predicate(logical.Left), Predicate(logical.Right)) };
            case CosmicQueryNot not:
                return Not(Predicate(not.Operand));
            case CosmicQueryComparison comparison:
                return Comparison(comparison);
            case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                return Identities(membership.Values.Select(value => (Guid)value.Value));
            default:
                throw new ArgumentException("Only admitted Qdrant native predicates are supported.");
        }
    }

    private static JsonNode Comparison(CosmicQueryComparison comparison)
    {
        if (comparison.Literal.Kind == CosmicQueryScalarKind.Null)
            throw new ArgumentException("Qdrant CQL null literals are not admitted.");
        var negate = comparison.Operator == CosmicQueryComparisonOperator.NotEqual;
        if (!negate && comparison.Operator != CosmicQueryComparisonOperator.Equal)
            throw new ArgumentException("Qdrant CQL admits equality and inequality only.");
        if (comparison.Path.IsMetadata)
        {
            object literal = comparison.Literal.Value;
            var bucket = literal is string ? "s" : literal is long ? "n" : "b";
            var key = MetadataField + "." + bucket + "." + MetadataKey(comparison.Path.Segments);
            var match = Match(key, Scalar(literal));
            if (!negate) return match;
            // Text != is the complement of equality; number and boolean != need a value of that type.
            if (literal is string) return Not(match);
            var absent = new JsonObject { ["is_empty"] = new JsonObject { ["key"] = key } };
            return new JsonObject { ["must_not"] = new JsonArray(absent, match) };
        }
        var field = comparison.Path.Segments.Single();
        JsonNode equal = field switch
        {
            "Id" => Identities(new[] { (Guid)comparison.Literal.Value }),
            "Name" => Match(NameField, Scalar(comparison.Literal.Value)),
            "Description" => Match(DescriptionField, Scalar(comparison.Literal.Value)),
            _ => throw new ArgumentException("Qdrant CQL field is not admitted.")
        };
        return negate ? Not(equal) : equal;
    }
}

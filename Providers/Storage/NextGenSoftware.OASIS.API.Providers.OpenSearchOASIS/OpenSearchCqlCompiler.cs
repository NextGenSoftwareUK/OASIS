using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS;

/// <summary>Compile admitted CQL to one OpenSearch bool query over the authorized catalogue. Dynamic mappings already
/// own name/description (text with a 256-character keyword), so CQL uses dedicated cqlName/cqlDescription keyword fields.
/// Name and Description are exact (byte-wise) keyword fields written with every holon; metadata stays refused
/// because dynamic mappings cannot keep CQL's typed domains apart. Nothing is evaluated in managed code.</summary>
public static class OpenSearchCqlCompiler
{
    /// <summary>Version of the CQL content fields written beside dataJson.</summary>
    public const int ContentVersion = 2; // 2 added nested cqlMeta
    /// <summary>Longer text is not indexed by the keyword field, so such documents are refused for content queries.</summary>
    public const int MaximumIndexedTextLength = 8191;

    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Ordering | CosmicQueryFeatures.Metadata |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality, AllStringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality, AllStringOperations, supportsOrdering: true)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator))),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    public static bool ExceedsIndexedText(string name, string description)
        => (name?.Length ?? 0) > MaximumIndexedTextLength || (description?.Length ?? 0) > MaximumIndexedTextLength;

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.OpenSearchOASIS);

    private static JsonArray Catalogue(IReadOnlyCollection<Guid> catalogue)
        => new(catalogue.Select(id => (JsonNode)JsonValue.Create(id.ToString("D"))).ToArray());

    /// <summary>Counts catalogue documents that were written before the content fields (or with unindexed text).</summary>
    public static JsonObject CompileReadinessCount(IReadOnlyCollection<Guid> catalogue) => new()
    {
        ["query"] = new JsonObject { ["bool"] = new JsonObject {
            ["filter"] = new JsonArray(new JsonObject { ["ids"] = new JsonObject { ["values"] = Catalogue(catalogue) } }),
            ["should"] = new JsonArray(
                new JsonObject { ["bool"] = new JsonObject { ["must_not"] = new JsonArray(new JsonObject { ["term"] = new JsonObject { ["cqlContentVersion"] = ContentVersion } }) } },
                new JsonObject { ["term"] = new JsonObject { ["cqlTextTruncated"] = true } }),
            ["minimum_should_match"] = 1 } }
    };

    /// <summary>The native _search body: catalogue, live rows, predicates, deterministic order and window.</summary>
    public static OASISResult<JsonObject> CompileSearch<T>(CosmicQuery<T> query, ProviderType authority, IReadOnlyCollection<Guid> catalogue) where T : IHolon
    {
        OASISResult<JsonObject> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null || catalogue == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query and catalogue are required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.OpenSearchOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit OpenSearch-authorized catalogue is required.");
        try
        {
            var filter = new JsonArray(
                new JsonObject { ["ids"] = new JsonObject { ["values"] = Catalogue(catalogue) } },
                new JsonObject { ["term"] = new JsonObject { ["isDeleted"] = false } });
            foreach (var predicate in query.BusinessPredicates) filter.Add(Predicate(predicate));
            var sort = new JsonArray();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("OpenSearch CQL orders by declared fields only.");
                var field = Field(ordering.Path);
                // NULL sorts first ascending (CLR/SQLite order); keyword order is byte-wise.
                sort.Add(new JsonObject { [field] = new JsonObject { ["order"] = ordering.Descending ? "desc" : "asc",
                    ["missing"] = ordering.Descending ? "_last" : "_first", ["unmapped_type"] = "keyword" } });
            }
            sort.Add(new JsonObject { ["cqlHolonId"] = new JsonObject { ["order"] = "asc", ["unmapped_type"] = "keyword" } });
            return new(new JsonObject
            {
                ["query"] = new JsonObject { ["bool"] = new JsonObject { ["filter"] = filter } },
                ["sort"] = sort,
                ["from"] = query.Offset,
                ["size"] = query.Limit ?? catalogue.Count,
                ["track_total_hits"] = false
            });
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }

    private static string Field(CosmicQueryPath path)
    {
        if (path.IsMetadata) throw new ArgumentException("OpenSearch CQL metadata is filtered through nested entries only.");
        return path.Segments.Single() switch
        {
            "Id" => "cqlHolonId",
            "Name" => "cqlName",
            "Description" => "cqlDescription",
            _ => throw new ArgumentException("OpenSearch CQL field is not admitted.")
        };
    }

    private static string Text(string value)
    {
        if (value.Contains('\0')) throw new ArgumentException("OpenSearch strings cannot contain NUL.");
        if (value.Length > MaximumIndexedTextLength) throw new ArgumentException("OpenSearch CQL text operands are limited to the indexed length.");
        return value;
    }

    // Wildcard patterns treat * ? and \ as syntax; escape them so the operand is literal.
    private static string Wildcard(string value)
    {
        var builder = new StringBuilder(value.Length + 8);
        foreach (var character in Text(value))
        {
            if (character is '*' or '?' or '\\') builder.Append('\\');
            builder.Append(character);
        }
        return builder.ToString();
    }

    private static JsonObject Not(JsonNode inner) => new() { ["bool"] = new JsonObject { ["must_not"] = new JsonArray(inner) } };

    // OpenSearch must_not matches documents where the field is absent, which is the CLR complement.
    private static JsonNode Predicate(CosmicQueryPredicate predicate)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean:
                return boolean.Value ? new JsonObject { ["match_all"] = new JsonObject() } : new JsonObject { ["match_none"] = new JsonObject() };
            case CosmicQueryLogical logical when logical.IsAnd:
                return new JsonObject { ["bool"] = new JsonObject { ["filter"] = new JsonArray(Predicate(logical.Left), Predicate(logical.Right)) } };
            case CosmicQueryLogical logical:
                return new JsonObject { ["bool"] = new JsonObject { ["should"] = new JsonArray(Predicate(logical.Left), Predicate(logical.Right)), ["minimum_should_match"] = 1 } };
            case CosmicQueryNot not:
                return Not(Predicate(not.Operand));
            case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                throw new ArgumentException("OpenSearch CQL null literals are not admitted.");
            case CosmicQueryComparison comparison when comparison.Path.IsMetadata:
                return CqlNestedMetadata.Comparison(comparison.Path, comparison.Operator,
                    comparison.Literal.Value is string operand ? Text(operand) : comparison.Literal.Value);
            case CosmicQueryComparison comparison:
                var field = Field(comparison.Path);
                var literal = comparison.Path.ValueType == typeof(Guid) ? ((Guid)comparison.Literal.Value).ToString("D") : Text((string)comparison.Literal.Value);
                var term = new JsonObject { ["term"] = new JsonObject { [field] = literal } };
                return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? Not(term) : term;
            case CosmicQueryStringMatch match:
                var target = match.Path.IsMetadata ? CqlNestedMetadata.Field + ".s" : Field(match.Path);
                JsonNode Scoped(JsonObject leaf) => match.Path.IsMetadata ? CqlNestedMetadata.Match(match.Path, leaf) : leaf;
                if (match.Operator == CosmicQueryStringOperator.StartsWith)
                    return Scoped(new JsonObject { ["prefix"] = new JsonObject { [target] = new JsonObject { ["value"] = Text(match.Value), ["case_insensitive"] = false } } });
                var pattern = match.Operator == CosmicQueryStringOperator.EndsWith ? "*" + Wildcard(match.Value) : "*" + Wildcard(match.Value) + "*";
                return Scoped(new JsonObject { ["wildcard"] = new JsonObject { [target] = new JsonObject { ["value"] = pattern, ["case_insensitive"] = false } } });
            case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                return new JsonObject { ["terms"] = new JsonObject { ["cqlHolonId"] = new JsonArray(membership.Values.Select(v => (JsonNode)JsonValue.Create(((Guid)v.Value).ToString("D"))).ToArray()) } };
            default:
                throw new ArgumentException("Only admitted OpenSearch native predicates are supported.");
        }
    }
}

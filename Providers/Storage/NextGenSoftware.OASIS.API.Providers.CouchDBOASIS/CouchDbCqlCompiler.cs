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

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS;

/// <summary>Compile admitted CQL to one CouchDB Mango selector over the authorized catalogue.
/// Literals are JSON values and regex operands are fully escaped; nothing is filtered in managed code.
/// Field ordering is refused: Mango sorts only indexed fields and drops documents missing them.</summary>
public static class CouchDbCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator));
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality, AllStringOperations),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality, AllStringOperations)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.CouchDBOASIS);

    /// <summary>The Mango request body: selector, _id-ordered window and conflict reporting.</summary>
    public static OASISResult<JsonObject> CompileFind<T>(CosmicQuery<T> query, ProviderType authority, IReadOnlyCollection<Guid> catalogue) where T : IHolon
    {
        OASISResult<JsonObject> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null || catalogue == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query and catalogue are required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.CouchDBOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit CouchDB-authorized catalogue is required.");
        if (query.Orderings.Count != 0) return Error("CQL_CAPABILITY_UNSUPPORTED", "CouchDB CQL orders by record identity only.");
        try
        {
            var conditions = new JsonArray
            {
                new JsonObject { ["_id"] = new JsonObject { ["$in"] = new JsonArray(catalogue.Select(id => (JsonNode)JsonValue.Create(id.ToString("D"))).ToArray()) } },
                new JsonObject { ["IsDeleted"] = new JsonObject { ["$ne"] = true } }
            };
            foreach (var predicate in query.BusinessPredicates) conditions.Add(Predicate(predicate));
            var body = new JsonObject
            {
                ["selector"] = new JsonObject { ["$and"] = conditions },
                ["sort"] = new JsonArray(new JsonObject { ["_id"] = "asc" }),
                ["skip"] = query.Offset,
                ["limit"] = query.Limit ?? catalogue.Count,
                ["conflicts"] = true
            };
            return new(body);
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }

    private static string Field(CosmicQueryPath path)
    {
        var segments = path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments) : path.Segments;
        // Mango field paths are dot-separated; escape literal dots and backslashes in keys.
        return string.Join(".", segments.Select(segment => {
            if (segment.Contains('\0')) throw new ArgumentException("CouchDB field keys cannot contain NUL.");
            return segment.Replace("\\", "\\\\").Replace(".", "\\.");
        }));
    }

    private static JsonObject On(CosmicQueryPath path, JsonObject test) => new() { [Field(path)] = test };

    // PCRE treats a backslash before any non-alphanumeric character as that literal character.
    private static string Literal(string value)
    {
        if (value.Contains('\0')) throw new ArgumentException("CouchDB strings cannot contain NUL.");
        var builder = new StringBuilder(value.Length * 2);
        foreach (var character in value)
        {
            if (!char.IsLetterOrDigit(character) && character < 128) builder.Append('\\');
            builder.Append(character);
        }
        return builder.ToString();
    }

    private static string Operator(CosmicQueryComparisonOperator operation) => operation switch
    {
        CosmicQueryComparisonOperator.Equal => "$eq", CosmicQueryComparisonOperator.NotEqual => "$ne",
        CosmicQueryComparisonOperator.GreaterThan => "$gt", CosmicQueryComparisonOperator.GreaterThanOrEqual => "$gte",
        CosmicQueryComparisonOperator.LessThan => "$lt", CosmicQueryComparisonOperator.LessThanOrEqual => "$lte",
        _ => throw new ArgumentException("Unknown CQL comparison operator.")
    };

    private static JsonNode Predicate(CosmicQueryPredicate predicate)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean:
                return boolean.Value ? new JsonObject { ["_id"] = new JsonObject { ["$gt"] = null } }
                    : new JsonObject { ["_id"] = new JsonObject { ["$exists"] = false } };
            case CosmicQueryLogical logical:
                return new JsonObject { [logical.IsAnd ? "$and" : "$or"] = new JsonArray(Predicate(logical.Left), Predicate(logical.Right)) };
            case CosmicQueryNot not:
                return new JsonObject { ["$not"] = Predicate(not.Operand) };
            case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                throw new ArgumentException("CouchDB CQL null literals are not admitted.");
            case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                return new JsonObject { ["_id"] = new JsonObject { [comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "$ne" : "$eq"] =
                    ((Guid)comparison.Literal.Value).ToString("D") } };
            case CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string):
                var value = (string)comparison.Literal.Value;
                if (value.Contains('\0')) throw new ArgumentException("CouchDB strings cannot contain NUL.");
                if (comparison.Operator == CosmicQueryComparisonOperator.Equal)
                    return On(comparison.Path, new JsonObject { ["$type"] = "string", ["$eq"] = value });
                // CLR string inequality is the complement of typed equality: present with any other value
                // (null, another type or another string), or absent.
                return new JsonObject { ["$or"] = new JsonArray(
                    On(comparison.Path, new JsonObject { ["$ne"] = value }),
                    On(comparison.Path, new JsonObject { ["$exists"] = false })) };
            case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long):
                // An integral JSON number ($mod applies to integers only); doubles never match a long path.
                return On(comparison.Path, new JsonObject { ["$type"] = "number", ["$mod"] = new JsonArray(1, 0),
                    [Operator(comparison.Operator)] = (long)comparison.Literal.Value });
            case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool):
                return On(comparison.Path, new JsonObject { ["$type"] = "boolean", [Operator(comparison.Operator)] = (bool)comparison.Literal.Value });
            case CosmicQueryStringMatch match:
                var escaped = Literal(match.Value);
                var pattern = match.Operator switch
                {
                    CosmicQueryStringOperator.Contains => escaped,
                    CosmicQueryStringOperator.StartsWith => "^" + escaped,
                    CosmicQueryStringOperator.EndsWith => escaped + "\\z",
                    _ => throw new ArgumentException("Unknown CQL string operator.")
                };
                return On(match.Path, new JsonObject { ["$type"] = "string", ["$regex"] = pattern });
            case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                return new JsonObject { ["_id"] = new JsonObject { ["$in"] = new JsonArray(membership.Values.Select(v => (JsonNode)JsonValue.Create(((Guid)v.Value).ToString("D"))).ToArray()) } };
            default:
                throw new ArgumentException("Only admitted CouchDB native predicates are supported.");
        }
    }
}

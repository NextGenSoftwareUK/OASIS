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
    public static OASISResult<JsonObject> CompileFind<T>(CosmicQuery<T> query, ProviderType authority, IReadOnlyCollection<Guid> catalogue, bool camelCaseTopLevel = false) where T : IHolon
    {
        OASISResult<JsonObject> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null || catalogue == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query and catalogue are required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        // PouchDB servers speak the CouchDB protocol; PouchDB proves Mango semantics in its own native journey.
        if (authority is not (ProviderType.CouchDBOASIS or ProviderType.PouchDBOASIS) || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit CouchDB-authorized catalogue is required.");
        if (query.Orderings.Count != 0) return Error("CQL_CAPABILITY_UNSUPPORTED", "CouchDB CQL orders by record identity only.");
        try
        {
            var conditions = new JsonArray
            {
                new JsonObject { ["_id"] = new JsonObject { ["$in"] = new JsonArray(catalogue.Select(id => (JsonNode)JsonValue.Create(id.ToString("D"))).ToArray()) } },
                new JsonObject { [camelCaseTopLevel ? "isDeleted" : "IsDeleted"] = new JsonObject { ["$ne"] = true } }
            };
            foreach (var predicate in query.BusinessPredicates) conditions.Add(Predicate(camelCaseTopLevel, predicate));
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

    private static string Field(bool camel, CosmicQueryPath path)
    {
        var segments = (path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments) : path.Segments).ToArray();
        // PouchDB documents carry camelCase top-level names; nested (metadata) keys keep their own spelling.
        if (camel) segments[0] = char.ToLowerInvariant(segments[0][0]) + segments[0].Substring(1);
        // Mango field paths are dot-separated; escape literal dots and backslashes in keys.
        return string.Join(".", segments.Select(segment => {
            if (segment.Contains('\0')) throw new ArgumentException("CouchDB field keys cannot contain NUL.");
            return segment.Replace("\\", "\\\\").Replace(".", "\\.");
        }));
    }

    private static JsonObject On(bool camel, CosmicQueryPath path, JsonObject test) => new() { [Field(camel, path)] = test };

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

    // CouchDB Mango's "$not" around a field selector never matches documents where that field is null,
    // absent or of another type, so NOT is pushed to the leaves (De Morgan) with explicit complements.
    private static JsonNode Predicate(bool camel, CosmicQueryPredicate predicate, bool negate = false)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean:
                return boolean.Value != negate ? new JsonObject { ["_id"] = new JsonObject { ["$gt"] = null } }
                    : new JsonObject { ["_id"] = new JsonObject { ["$exists"] = false } };
            case CosmicQueryLogical logical:
                return new JsonObject { [logical.IsAnd != negate ? "$and" : "$or"] = new JsonArray(Predicate(camel, logical.Left, negate), Predicate(camel, logical.Right, negate)) };
            case CosmicQueryNot not:
                return Predicate(camel, not.Operand, !negate);
            case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                throw new ArgumentException("CouchDB CQL null literals are not admitted.");
            case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                var unequalId = (comparison.Operator == CosmicQueryComparisonOperator.NotEqual) != negate;
                return new JsonObject { ["_id"] = new JsonObject { [unequalId ? "$ne" : "$eq"] = ((Guid)comparison.Literal.Value).ToString("D") } };
            case CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string):
                var value = (string)comparison.Literal.Value;
                if (value.Contains('\0')) throw new ArgumentException("CouchDB strings cannot contain NUL.");
                // CLR string inequality is the complement of typed equality: present with any other value, or absent.
                return (comparison.Operator == CosmicQueryComparisonOperator.NotEqual) == negate
                    ? On(camel, comparison.Path, new JsonObject { ["$type"] = "string", ["$eq"] = value })
                    : new JsonObject { ["$or"] = new JsonArray(On(camel, comparison.Path, new JsonObject { ["$ne"] = value }),
                        On(camel, comparison.Path, new JsonObject { ["$exists"] = false })) };
            case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long):
                // An integral JSON number ($mod applies to integers only); doubles never match a long path.
                var operation = comparison.Operator;
                var integral = On(camel, comparison.Path, new JsonObject { ["$type"] = "number", ["$mod"] = new JsonArray(1, 0),
                    [Operator(negate ? Inverse(operation) : operation)] = (long)comparison.Literal.Value });
                return negate ? new JsonObject { ["$or"] = new JsonArray(integral, NotOfType(camel, comparison.Path, "number"),
                    On(camel, comparison.Path, new JsonObject { ["$type"] = "number", ["$not"] = new JsonObject { ["$mod"] = new JsonArray(1, 0) } })) } : integral;
            case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool):
                var unequal = (comparison.Operator == CosmicQueryComparisonOperator.NotEqual) != negate;
                var typed = On(camel, comparison.Path, new JsonObject { ["$type"] = "boolean", [unequal ? "$ne" : "$eq"] = (bool)comparison.Literal.Value });
                return negate ? new JsonObject { ["$or"] = new JsonArray(typed, NotOfType(camel, comparison.Path, "boolean")) } : typed;
            case CosmicQueryStringMatch match:
                var escaped = Literal(match.Value);
                var pattern = match.Operator switch
                {
                    CosmicQueryStringOperator.Contains => escaped,
                    CosmicQueryStringOperator.StartsWith => "^" + escaped,
                    CosmicQueryStringOperator.EndsWith => escaped + "\\z",
                    _ => throw new ArgumentException("Unknown CQL string operator.")
                };
                if (!negate) return On(camel, match.Path, new JsonObject { ["$type"] = "string", ["$regex"] = pattern });
                // Field-level "$not" over the regex on a typed string, or any non-string/absent value.
                return new JsonObject { ["$or"] = new JsonArray(
                    On(camel, match.Path, new JsonObject { ["$type"] = "string", ["$not"] = new JsonObject { ["$regex"] = pattern } }),
                    NotOfType(camel, match.Path, "string")) };
            case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                return new JsonObject { ["_id"] = new JsonObject { [negate ? "$nin" : "$in"] = new JsonArray(membership.Values.Select(v => (JsonNode)JsonValue.Create(((Guid)v.Value).ToString("D"))).ToArray()) } };
            default:
                throw new ArgumentException("Only admitted CouchDB native predicates are supported.");
        }
    }

    private static CosmicQueryComparisonOperator Inverse(CosmicQueryComparisonOperator operation) => operation switch
    {
        CosmicQueryComparisonOperator.Equal => CosmicQueryComparisonOperator.NotEqual,
        CosmicQueryComparisonOperator.NotEqual => CosmicQueryComparisonOperator.Equal,
        CosmicQueryComparisonOperator.GreaterThan => CosmicQueryComparisonOperator.LessThanOrEqual,
        CosmicQueryComparisonOperator.GreaterThanOrEqual => CosmicQueryComparisonOperator.LessThan,
        CosmicQueryComparisonOperator.LessThan => CosmicQueryComparisonOperator.GreaterThanOrEqual,
        CosmicQueryComparisonOperator.LessThanOrEqual => CosmicQueryComparisonOperator.GreaterThan,
        _ => throw new ArgumentException("Unknown CQL comparison operator.")
    };

    // Absent, or present with any JSON type other than the expected one.
    private static JsonObject NotOfType(bool camel, CosmicQueryPath path, string type)
    {
        var alternatives = new JsonArray(On(camel, path, new JsonObject { ["$exists"] = false }));
        foreach (var other in new[] { "null", "boolean", "number", "string", "array", "object" })
            if (other != type) alternatives.Add(On(camel, path, new JsonObject { ["$type"] = other }));
        return new JsonObject { ["$or"] = alternatives };
    }
}

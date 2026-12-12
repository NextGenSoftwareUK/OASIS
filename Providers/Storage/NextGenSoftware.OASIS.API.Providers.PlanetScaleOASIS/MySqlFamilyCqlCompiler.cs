using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS;

/// <summary>Generic MySQL-family CQL compiler (PlanetScale, MySQL, MariaDB) over a <c>data_json</c> stored-record column.
/// JSON_TYPE keeps CQL's typed domains apart and utf8mb4_bin makes text comparison byte-wise. Every value is an
/// <c>@</c> parameter. A provider passes its own authority; content is granted only to authorities with a native proof.</summary>
public static class MySqlFamilyCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator));
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata | CosmicQueryFeatures.Ordering |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), AllComparisons, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    /// <summary>Authorities whose MySQL-family engine has passed the native breadth journey.</summary>
    public static CosmicQueryCapabilities CapabilitiesFor(ProviderType authority)
        => authority == ProviderType.PlanetScaleOASIS ? Capabilities : BoundedIdentityCqlCompiler.Capabilities;

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, authority);

    public sealed record NativeSelection(string Where, string OrderBy, IReadOnlyList<(string Name, object Value)> Parameters);

    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = CapabilitiesFor(authority).Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit MySQL-family authorized catalogue is required.");
        var parameters = new List<(string, object)>();
        string Bind(object value)
        {
            if (parameters.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "@cql" + parameters.Count;
            parameters.Add((name, value));
            return name;
        }
        string Path(CosmicQueryPath path)
        {
            var segments = path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments) : path.Segments;
            var text = "$";
            foreach (var segment in segments)
            {
                if (segment.Length == 0 || segment.IndexOfAny(new[] { '"', '\\', '\0' }) >= 0)
                    throw new ArgumentException("MySQL JSON path keys cannot contain quotes, backslashes or NUL.");
                text += ".\"" + segment + "\"";
            }
            return Bind(text);
        }
        string Type(string path) => "JSON_TYPE(JSON_EXTRACT(data_json," + path + "))";
        string Text(string path) => "(JSON_UNQUOTE(JSON_EXTRACT(data_json," + path + ")) COLLATE utf8mb4_bin)";
        string Literal(string value)
        {
            if (value.Contains('\0')) throw new ArgumentException("MySQL strings cannot contain NUL.");
            return "(CAST(" + Bind(value) + " AS CHAR CHARACTER SET utf8mb4) COLLATE utf8mb4_bin)";
        }
        string Symbol(CosmicQueryComparisonOperator operation) => operation switch
        {
            CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "=",
            CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
            CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        // Every leaf is two-valued (absent, null and wrong types are FALSE) before NOT/AND/OR composition.
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "TRUE" : "FALSE";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("MySQL CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                    var id = "(id=" + Bind(((Guid)comparison.Literal.Value).ToString("D")) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + id + ")" : id;
                case CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string):
                {
                    var path = Path(comparison.Path);
                    var test = "COALESCE(" + Type(path) + "='STRING' AND " + Text(path) + Symbol(comparison.Operator) + Literal((string)comparison.Literal.Value) + ",FALSE)";
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + test + ")" : "(" + test + ")";
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long):
                {
                    var path = Path(comparison.Path);
                    var symbol = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "<>" : Symbol(comparison.Operator);
                    // Only an integral JSON number within Int64; doubles and unsigned values above Int64 never match.
                    return "(COALESCE(" + Type(path) + "='INTEGER' AND CAST(JSON_EXTRACT(data_json," + path + ") AS SIGNED)" + symbol + Bind((long)comparison.Literal.Value) + ",FALSE))";
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool):
                {
                    var path = Path(comparison.Path);
                    var expected = (bool)comparison.Literal.Value == (comparison.Operator == CosmicQueryComparisonOperator.Equal);
                    return "(COALESCE(" + Type(path) + "='BOOLEAN' AND JSON_EXTRACT(data_json," + path + ")=" + (expected ? "TRUE" : "FALSE") + ",FALSE))";
                }
                case CosmicQueryStringMatch match:
                {
                    var path = Path(match.Path);
                    var operand = Literal(match.Value);
                    var test = match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => "LOCATE(" + operand + "," + Text(path) + ")>0",
                        CosmicQueryStringOperator.StartsWith => "LEFT(" + Text(path) + ",CHAR_LENGTH(" + operand + "))=" + operand,
                        CosmicQueryStringOperator.EndsWith => "RIGHT(" + Text(path) + ",CHAR_LENGTH(" + operand + "))=" + operand,
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    };
                    return "(COALESCE(" + Type(path) + "='STRING' AND " + test + ",FALSE))";
                }
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                    return membership.Values.Count == 0 ? "FALSE"
                        : "(id IN (" + string.Join(",", membership.Values.Select(v => Bind(((Guid)v.Value).ToString("D")))) + "))";
                default:
                    throw new ArgumentException("Only admitted MySQL native predicates are supported.");
            }
        }
        try
        {
            var where = string.Join(" AND ", query.BusinessPredicates.Select(Predicate));
            var orders = new List<string>();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("MySQL CQL orders by declared fields only.");
                var field = ordering.Path.Segments.Single();
                var direction = ordering.Descending ? " DESC" : " ASC";
                if (field == "Id") { orders.Add("(id COLLATE utf8mb4_bin)" + direction); continue; }
                var path = Path(ordering.Path);
                var key = "(CASE WHEN " + Type(path) + "='STRING' THEN " + Text(path) + " END)";
                // MySQL sorts NULL first ascending and last descending, matching CLR/SQLite order.
                orders.Add(key + direction);
            }
            orders.Add("(id COLLATE utf8mb4_bin)");
            return new(new NativeSelection(where.Length == 0 ? "TRUE" : where, string.Join(",", orders), parameters));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

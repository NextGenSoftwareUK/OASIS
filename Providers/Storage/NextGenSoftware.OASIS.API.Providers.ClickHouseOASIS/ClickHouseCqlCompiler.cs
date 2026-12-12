using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS;

/// <summary>Compile admitted CQL to one parameterized ClickHouse WHERE/ORDER BY over the stored holon JSON and the
/// authorized catalogue. ClickHouse String comparison is byte-wise, and JSONType keeps CQL's typed domains apart.</summary>
public static class ClickHouseCqlCompiler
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

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.ClickHouseOASIS);

    /// <summary>The native filter and ordering; every value is a typed ClickHouse query parameter.</summary>
    public sealed record NativeSelection(string Where, string OrderBy, IReadOnlyList<(string Name, object Value)> Parameters);

    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.ClickHouseOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit ClickHouse-authorized catalogue is required.");
        var parameters = new List<(string, object)>();
        string Bind(object value, string type)
        {
            if (parameters.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "cql" + parameters.Count;
            parameters.Add((name, value));
            return "{" + name + ":" + type + "}";
        }
        string Keys(CosmicQueryPath path)
        {
            var segments = path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments) : path.Segments;
            return string.Join(",", segments.Select(segment =>
            {
                if (segment.Contains('\0')) throw new ArgumentException("ClickHouse JSON keys cannot contain NUL.");
                return Bind(segment, "String");
            }));
        }
        string Type(string keys) => "JSONType(data_json," + keys + ")";
        string Text(string keys) => "JSONExtractString(data_json," + keys + ")";
        string Symbol(CosmicQueryComparisonOperator operation) => operation switch
        {
            CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "!=",
            CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
            CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        string Literal(string value)
        {
            if (value.Contains('\0')) throw new ArgumentException("ClickHouse strings cannot contain NUL.");
            return Bind(value, "String");
        }
        // Every leaf is two-valued (absent, null and wrong types are false) before NOT/AND/OR composition.
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "1" : "0";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("ClickHouse CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                    return "(id" + (comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "!=" : "=") + Bind((Guid)comparison.Literal.Value, "UUID") + ")";
                case CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string):
                {
                    var keys = Keys(comparison.Path);
                    var operation = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? CosmicQueryComparisonOperator.Equal : comparison.Operator;
                    var test = "(" + Type(keys) + "='String' AND " + Text(keys) + Symbol(operation) + Literal((string)comparison.Literal.Value) + ")";
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + test + ")" : test;
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long):
                {
                    var keys = Keys(comparison.Path);
                    // Only an integral JSON number within Int64; doubles and larger integers never match a long path.
                    var value = "JSONExtract(data_json," + keys + ",'Nullable(Int64)')";
                    return "(" + Type(keys) + " IN ('Int64','UInt64') AND ifNull(" + value + Symbol(comparison.Operator) + Bind((long)comparison.Literal.Value, "Int64") +
                        " AND JSONExtractRaw(data_json," + keys + ")=toString(" + value + "),0))";
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool):
                {
                    var keys = Keys(comparison.Path);
                    var symbol = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "!=" : "=";
                    return "(" + Type(keys) + "='Bool' AND JSONExtractBool(data_json," + keys + ")" + symbol + Bind((bool)comparison.Literal.Value ? 1 : 0, "UInt8") + ")";
                }
                case CosmicQueryStringMatch match:
                {
                    var keys = Keys(match.Path);
                    var operand = Literal(match.Value);
                    var test = match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => "position(" + Text(keys) + "," + operand + ")>0",
                        CosmicQueryStringOperator.StartsWith => "startsWith(" + Text(keys) + "," + operand + ")",
                        CosmicQueryStringOperator.EndsWith => "endsWith(" + Text(keys) + "," + operand + ")",
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    };
                    return "(" + Type(keys) + "='String' AND " + test + ")";
                }
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                    return membership.Values.Count == 0 ? "0"
                        : "(id IN (" + string.Join(",", membership.Values.Select(v => Bind((Guid)v.Value, "UUID"))) + "))";
                default:
                    throw new ArgumentException("Only admitted ClickHouse native predicates are supported.");
            }
        }
        try
        {
            var where = string.Join(" AND ", query.BusinessPredicates.Select(Predicate));
            var orders = new List<string>();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("ClickHouse CQL orders by declared fields only.");
                var field = ordering.Path.Segments.Single();
                var direction = ordering.Descending ? " DESC NULLS LAST" : " ASC NULLS FIRST";
                if (field == "Id") { orders.Add("toString(id)" + direction); continue; }
                var keys = Keys(ordering.Path);
                // NULL sorts first ascending (CLR/SQLite order); byte-wise String order.
                orders.Add("if(" + Type(keys) + "='String'," + Text(keys) + ",NULL)" + direction);
            }
            orders.Add("toString(id)");
            return new(new NativeSelection(where.Length == 0 ? "1" : where, string.Join(",", orders), parameters));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

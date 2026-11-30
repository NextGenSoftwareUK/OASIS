using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS;

/// <summary>Compile admitted CQL to one SQL++ (N1QL) query over the authorized keys. The stored record is decoded
/// natively with DECODE_JSON; TYPE() keeps CQL's typed domains apart and SQL++ compares strings by raw bytes.
/// Every value and metadata key is a named parameter.</summary>
public static class CouchbaseCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator));
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };
    // SQL++ numbers are IEEE doubles: integers are exact only within +/- 2^53.
    private const long MaximumExactInteger = 9007199254740992L;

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
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.CouchbaseOASIS);

    public sealed record NativeSelection(string Where, string OrderBy, IReadOnlyDictionary<string, object> Parameters);

    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.CouchbaseOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit Couchbase-authorized catalogue is required.");
        var parameters = new Dictionary<string, object>(StringComparer.Ordinal);
        string Bind(object value)
        {
            if (parameters.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "cql" + parameters.Count;
            parameters[name] = value;
            return "$" + name;
        }
        string Value(CosmicQueryPath path)
        {
            var text = "d";
            foreach (var segment in path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments) : path.Segments)
            {
                if (segment.Contains('\0')) throw new ArgumentException("Couchbase field names cannot contain NUL.");
                text += ".[" + Bind(segment) + "]";
            }
            return text;
        }
        string Literal(string value)
        {
            if (value.Contains('\0')) throw new ArgumentException("Couchbase strings cannot contain NUL.");
            return Bind(value);
        }
        string Symbol(CosmicQueryComparisonOperator operation) => operation switch
        {
            CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "=",
            CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
            CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        // MISSING and NULL become FALSE before NOT/AND/OR composition.
        string Strict(string expression) => "IFMISSINGORNULL(" + expression + ", FALSE)";
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "TRUE" : "FALSE";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("Couchbase CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                    var id = "(META(h).id = " + Bind(((Guid)comparison.Literal.Value).ToString("D")) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + id + ")" : id;
                case CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string):
                {
                    var value = Value(comparison.Path);
                    var test = Strict("TYPE(" + value + ") = \"string\" AND " + value + " " + Symbol(comparison.Operator) + " " + Literal((string)comparison.Literal.Value));
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + test + ")" : test;
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long):
                {
                    var value = Value(comparison.Path);
                    var literal = (long)comparison.Literal.Value;
                    if (Math.Abs(literal) > MaximumExactInteger) throw new ArgumentException("Couchbase integers are exact only within 2^53.");
                    var symbol = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "!=" : Symbol(comparison.Operator);
                    // An integral JSON number within the exact range; doubles never match a long path.
                    return Strict("TYPE(" + value + ") = \"number\" AND " + value + " = TRUNC(" + value + ") AND ABS(" + value + ") <= " + MaximumExactInteger +
                        " AND " + value + " " + symbol + " " + Bind(literal));
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool):
                {
                    var value = Value(comparison.Path);
                    var symbol = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "!=" : "=";
                    return Strict("TYPE(" + value + ") = \"boolean\" AND " + value + " " + symbol + " " + Bind((bool)comparison.Literal.Value));
                }
                case CosmicQueryStringMatch match:
                {
                    var value = Value(match.Path);
                    var operand = Literal(match.Value);
                    var test = match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => "CONTAINS(" + value + ", " + operand + ")",
                        CosmicQueryStringOperator.StartsWith => "POSITION(" + value + ", " + operand + ") = 0",
                        CosmicQueryStringOperator.EndsWith => "LENGTH(" + value + ") >= LENGTH(" + operand + ") AND SUBSTR(" + value + ", LENGTH(" + value + ") - LENGTH(" + operand + ")) = " + operand,
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    };
                    return Strict("TYPE(" + value + ") = \"string\" AND " + test);
                }
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                    return "(META(h).id IN " + Bind(membership.Values.Select(v => ((Guid)v.Value).ToString("D")).ToArray()) + ")";
                default:
                    throw new ArgumentException("Only admitted Couchbase native predicates are supported.");
            }
        }
        try
        {
            var where = string.Join(" AND ", query.BusinessPredicates.Select(Predicate));
            var orders = new List<string>();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("Couchbase CQL orders by declared fields only.");
                var field = ordering.Path.Segments.Single();
                var direction = ordering.Descending ? " DESC" : " ASC";
                if (field == "Id") { orders.Add("META(h).id" + direction); continue; }
                var value = Value(ordering.Path);
                // SQL++ sorts NULL first ascending and last descending, matching CLR/SQLite order; strings by raw bytes.
                orders.Add("(CASE WHEN TYPE(" + value + ") = \"string\" THEN " + value + " ELSE NULL END)" + direction);
            }
            orders.Add("META(h).id ASC");
            return new(new NativeSelection(where.Length == 0 ? "TRUE" : where, string.Join(", ", orders), parameters));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

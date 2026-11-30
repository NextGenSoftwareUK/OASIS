using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS;

/// <summary>Compile admitted CQL to one AQL query over the authorized catalogue. AQL equality, STARTS_WITH and
/// CONTAINS are exact; its string &lt;, &gt; and SORT use ICU collation, so text ranges and Name/Description ordering
/// are refused rather than given non-ordinal results. Every value and attribute name is a bind variable.</summary>
public static class ArangoDbCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator));
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };
    // AQL numbers are IEEE doubles: integers are exact only within +/- 2^53.
    private const long MaximumExactInteger = 9007199254740992L;

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata | CosmicQueryFeatures.Ordering |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality, AllStringOperations),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality, AllStringOperations)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.ArangoDBOASIS);

    public sealed record NativeSelection(string Filter, string Sort, IReadOnlyDictionary<string, object> BindVars);

    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.ArangoDBOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit ArangoDB-authorized catalogue is required.");
        var bind = new Dictionary<string, object>(StringComparer.Ordinal);
        string Bind(object value)
        {
            if (bind.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "cql" + bind.Count;
            bind[name] = value;
            return "@" + name;
        }
        string Value(CosmicQueryPath path)
        {
            if (!path.IsMetadata)
                return path.Segments.Single() switch
                {
                    "Name" => "d.name",
                    "Description" => "d.description",
                    _ => throw new ArgumentException("ArangoDB CQL field is not admitted.")
                };
            var text = "d.metaData";
            foreach (var segment in path.Segments)
            {
                if (segment.Contains('\0')) throw new ArgumentException("ArangoDB attribute names cannot contain NUL.");
                text += "[" + Bind(segment) + "]";
            }
            return text;
        }
        string Literal(string value)
        {
            if (value.Contains('\0')) throw new ArgumentException("ArangoDB strings cannot contain NUL.");
            return Bind(value);
        }
        string Symbol(CosmicQueryComparisonOperator operation) => operation switch
        {
            CosmicQueryComparisonOperator.Equal => "==", CosmicQueryComparisonOperator.NotEqual => "!=",
            CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
            CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        // Every leaf is a strict boolean (absent, null and wrong types are false) before NOT/AND/OR composition.
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "true" : "false";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("ArangoDB CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                    return "(d._key " + (comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "!=" : "==") + " " + Bind(((Guid)comparison.Literal.Value).ToString("D")) + ")";
                case CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string):
                {
                    var value = Value(comparison.Path);
                    var equal = "(IS_STRING(" + value + ") AND " + value + " == " + Literal((string)comparison.Literal.Value) + ")";
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + equal + ")" : equal;
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long):
                {
                    var value = Value(comparison.Path);
                    var literal = (long)comparison.Literal.Value;
                    if (Math.Abs(literal) > MaximumExactInteger) throw new ArgumentException("ArangoDB integers are exact only within 2^53.");
                    // An integral JSON number within the exact range; doubles never match a long path.
                    return "(IS_NUMBER(" + value + ") AND " + value + " == FLOOR(" + value + ") AND ABS(" + value + ") <= " + MaximumExactInteger +
                        " AND " + value + " " + Symbol(comparison.Operator) + " " + Bind(literal) + ")";
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool):
                {
                    var value = Value(comparison.Path);
                    return "(IS_BOOL(" + value + ") AND " + value + " " + Symbol(comparison.Operator) + " " + Bind((bool)comparison.Literal.Value) + ")";
                }
                case CosmicQueryStringMatch match:
                {
                    var value = Value(match.Path);
                    var operand = Literal(match.Value);
                    var test = match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => "CONTAINS(" + value + ", " + operand + ")",
                        CosmicQueryStringOperator.StartsWith => "STARTS_WITH(" + value + ", " + operand + ")",
                        CosmicQueryStringOperator.EndsWith => "RIGHT(" + value + ", CHAR_LENGTH(" + operand + ")) == " + operand,
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    };
                    return "(IS_STRING(" + value + ") AND " + test + ")";
                }
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                    return "(d._key IN " + Bind(membership.Values.Select(v => ((Guid)v.Value).ToString("D")).ToArray()) + ")";
                default:
                    throw new ArgumentException("Only admitted ArangoDB native predicates are supported.");
            }
        }
        try
        {
            var filter = string.Join(" AND ", query.BusinessPredicates.Select(Predicate));
            var sort = new List<string>();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata || ordering.Path.Segments.Single() != "Id")
                    throw new ArgumentException("ArangoDB SORT uses ICU collation; CQL orders by identity only.");
                sort.Add("d._key " + (ordering.Descending ? "DESC" : "ASC"));
            }
            sort.Add("d._key ASC");
            return new(new NativeSelection(filter.Length == 0 ? "true" : filter, string.Join(", ", sort), bind));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS;

/// <summary>Compile admitted CQL to SQLite JSON1 over the local <c>data_json</c> column Litestream replicates.
/// Every leaf is two-valued (absent, null and wrong types are false); every value and JSON path is a parameter.</summary>
public static class LitestreamCqlCompiler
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
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.LitestreamOASIS);

    /// <summary>The native filter and ordering, with every value bound as a named parameter.</summary>
    public sealed record NativeSelection(string Where, string OrderBy, IReadOnlyList<(string Name, object Value)> Parameters);

    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.LitestreamOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit Litestream-authorized catalogue is required.");
        var parameters = new List<(string, object)>();
        string Bind(object value)
        {
            if (parameters.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "cql" + parameters.Count;
            parameters.Add((name, value));
            return "$" + name;
        }
        string Path(CosmicQueryPath path)
        {
            // Litestream stores camelCase property names; dictionary (metadata) keys keep their own spelling.
            var segments = path.IsMetadata ? new[] { "metaData" }.Concat(path.Segments)
                : path.Segments.Select(segment => JsonNamingPolicy.CamelCase.ConvertName(segment));
            var text = "$";
            foreach (var segment in segments)
            {
                if (segment.Length == 0 || segment.IndexOfAny(new[] { '"', '\\', '\0' }) >= 0)
                    throw new ArgumentException("SQLite JSON path keys cannot contain quotes, backslashes or NUL.");
                text += ".\"" + segment + "\"";
            }
            return Bind(text);
        }
        string Type(string path) => "json_type(data_json," + path + ")";
        string Text(string path) => "json_extract(data_json," + path + ")";
        string Symbol(CosmicQueryComparisonOperator operation) => operation switch
        {
            CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "=",
            CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
            CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        string Literal(string value)
        {
            if (value.Contains('\0')) throw new ArgumentException("SQLite strings cannot contain NUL.");
            return Bind(value);
        }
        // Every leaf is two-valued (absent, null and wrong types are FALSE) before NOT/AND/OR composition.
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "TRUE" : "FALSE";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("SQLite CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                    var id = "(id=" + Bind(((Guid)comparison.Literal.Value).ToString("D")) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + id + ")" : id;
                case CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string):
                {
                    var path = Path(comparison.Path);
                    var test = "COALESCE(" + Type(path) + "='text' AND " + Text(path) + Symbol(comparison.Operator) + Literal((string)comparison.Literal.Value) + ",FALSE)";
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + test + ")" : "(" + test + ")";
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long):
                {
                    var path = Path(comparison.Path);
                    var value = Bind((long)comparison.Literal.Value);
                    var symbol = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "<>" : Symbol(comparison.Operator);
                    // Only an integral JSON number within Int64 (SQLite json_type 'integer'); doubles and larger integers are 'real'.
                    return "(COALESCE(" + Type(path) + "='integer' AND json_extract(data_json," + path + ")" + symbol + value + ",FALSE))";
                }
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool):
                {
                    var path = Path(comparison.Path);
                    var symbol = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "<>" : "=";
                    return "(COALESCE(" + Type(path) + " IN ('true','false') AND (" + Type(path) + "='true')" + symbol + Bind((bool)comparison.Literal.Value ? 1L : 0L) + ",FALSE))";
                }
                case CosmicQueryStringMatch match:
                {
                    var path = Path(match.Path);
                    var operand = Literal(match.Value);
                    var test = match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => "instr(" + Text(path) + "," + operand + ")>0",
                        CosmicQueryStringOperator.StartsWith => "substr(" + Text(path) + ",1,length(" + operand + "))=" + operand,
                        CosmicQueryStringOperator.EndsWith => "(length(" + operand + ")=0 OR (length(" + Text(path) + ")>=length(" + operand + ") AND substr(" + Text(path) + ",-length(" + operand + "))=" + operand + "))",
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    };
                    return "(COALESCE(" + Type(path) + "='text' AND " + test + ",FALSE))";
                }
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                    return membership.Values.Count == 0 ? "FALSE"
                        : "(id IN (" + string.Join(",", membership.Values.Select(v => Bind(((Guid)v.Value).ToString("D")))) + "))";
                default:
                    throw new ArgumentException("Only admitted SQLite native predicates are supported.");
            }
        }
        try
        {
            var where = string.Join(" AND ", query.BusinessPredicates.Select(Predicate));
            var orders = new List<string>();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("SQLite CQL orders by declared fields only.");
                var field = ordering.Path.Segments.Single();
                var direction = ordering.Descending ? " DESC NULLS LAST" : " ASC NULLS FIRST";
                if (field == "Id") { orders.Add("id" + direction); continue; }
                var path = Path(ordering.Path);
                // NULL sorts first ascending (CLR order); BINARY collation compares UTF-8 bytes.
                orders.Add("(CASE WHEN " + Type(path) + "='text' THEN " + Text(path) + " END) COLLATE BINARY" + direction);
            }
            orders.Add("id COLLATE BINARY");
            return new(new NativeSelection(where.Length == 0 ? "TRUE" : where, string.Join(",", orders), parameters));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

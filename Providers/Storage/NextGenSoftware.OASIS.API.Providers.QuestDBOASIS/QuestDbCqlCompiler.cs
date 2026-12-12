using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.QuestDBOASIS;

/// <summary>Bind shared bounded-key algebra to this exact storage authority.</summary>
public static class QuestDBCqlCompiler
{
    public static CosmicQueryCapabilities Capabilities => ContentCapabilities;

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.QuestDBOASIS);

    private static readonly CosmicQueryComparisonOperator[] AllComparisons = (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator));
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    /// <summary>Content over json_extract of the stored record: Name/Description are always JSON strings there, so text
    /// comparison is exact. Metadata stays refused because json_extract returns text for every JSON type.</summary>
    public static CosmicQueryCapabilities ContentCapabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Ordering |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true)
        });

    public sealed record NativeSelection(string Where, string OrderBy, IReadOnlyList<(string Name, string Value)> Parameters);

    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = ContentCapabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.QuestDBOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit QuestDB-authorized catalogue is required.");
        var parameters = new List<(string, string)>();
        string Bind(string value)
        {
            if (value.Contains('\u0000')) throw new ArgumentException("QuestDB strings cannot contain NUL.");
            if (parameters.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "cql" + parameters.Count;
            parameters.Add((name, value));
            return "@" + name;
        }
        string Field(System.Collections.Generic.IReadOnlyList<string> segments) => segments[0] switch
        {
            "Name" => "json_extract(data, '$.Name')",
            "Description" => "json_extract(data, '$.Description')",
            _ => throw new ArgumentException("QuestDB CQL field is not admitted.")
        };
        string Symbol(CosmicQueryComparisonOperator operation) => operation switch
        {
            CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "=",
            CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
            CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        // Every leaf is two-valued (NULL becomes false) before NOT/AND/OR composition.
        string Strict(string expression) => "coalesce(" + expression + ", false)";
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "true" : "false";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("QuestDB CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata:
                    throw new ArgumentException("QuestDB CQL metadata is not admitted.");
                case CosmicQueryComparison comparison when comparison.Path.Segments[0] == "Id":
                    var id = "(id = " + Bind(((Guid)comparison.Literal.Value).ToString("D")) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + id + ")" : id;
                case CosmicQueryComparison comparison:
                    var test = Strict(Field(comparison.Path.Segments) + " " + Symbol(comparison.Operator) + " " + Bind((string)comparison.Literal.Value));
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + test + ")" : test;
                case CosmicQueryStringMatch match when !match.Path.IsMetadata:
                    var field = Field(match.Path.Segments);
                    var operand = Bind(match.Value);
                    return Strict(match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => "strpos(" + field + ", " + operand + ") > 0",
                        CosmicQueryStringOperator.StartsWith => "starts_with(" + field + ", " + operand + ")",
                        CosmicQueryStringOperator.EndsWith => "right(" + field + ", length(" + operand + ")) = " + operand,
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    });
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments[0] == "Id":
                    return membership.Values.Count == 0 ? "false" : "(id IN (" + string.Join(", ", System.Linq.Enumerable.Select(membership.Values, v => Bind(((Guid)v.Value).ToString("D")))) + "))";
                default:
                    throw new ArgumentException("Only admitted QuestDB native predicates are supported.");
            }
        }
        try
        {
            var where = string.Join(" AND ", System.Linq.Enumerable.Select(query.BusinessPredicates, Predicate));
            var orders = new List<string>();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("QuestDB CQL orders by declared fields only.");
                orders.Add((ordering.Path.Segments[0] == "Id" ? "id" : Field(ordering.Path.Segments)) + (ordering.Descending ? " DESC" : " ASC"));
            }
            orders.Add("id ASC");
            return new(new NativeSelection(where.Length == 0 ? "true" : where, string.Join(", ", orders), parameters));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

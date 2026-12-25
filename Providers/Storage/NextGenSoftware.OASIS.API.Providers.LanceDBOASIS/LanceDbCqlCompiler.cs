using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS;

/// <summary>
/// Identity selections use the shared bounded-key algebra. Content selections compile to one LanceDB SQL filter over
/// the content rows of <see cref="LanceDbContent"/>. The filtered columns are never null, so SQL NOT is the exact
/// complement, including absent values: text != is NOT equality, while number and true/false != also require a value
/// of that type. Ordering of results is not available and is refused.
/// </summary>
public static class LanceDBCqlCompiler
{
    private const string True = "key IS NOT NULL";
    private const string False = "key IS NULL";

    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>()),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality, AllStringOperations),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality, AllStringOperations)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator))),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.LanceDBOASIS);

    /// <summary>The filter for the business predicates; the caller restricts it to the authorized identities.</summary>
    public static OASISResult<string> CompileFilter<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<string> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.LanceDBOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit LanceDB-authorized catalogue is required.");
        try
        {
            var parts = query.BusinessPredicates.Select(predicate => Predicate(predicate)).ToArray();
            return new OASISResult<string>(parts.Length == 0 ? True : string.Join(" AND ", parts));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }

    /// <summary>The key of the content row of one holon.</summary>
    internal static string ContentKey(Guid id) => LanceDbContent.Key("oasis/holon/" + id.ToString("N"));

    private static string Predicate(CosmicQueryPredicate predicate)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean:
                return boolean.Value ? True : False;
            case CosmicQueryLogical logical:
                return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
            case CosmicQueryNot not:
                return "(NOT " + Predicate(not.Operand) + ")";
            case CosmicQueryComparison comparison:
                return Comparison(comparison);
            case CosmicQueryStringMatch match:
                return Match(match);
            case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                return membership.Values.Count == 0
                    ? False
                    : "(key IN (" + string.Join(",", membership.Values.Select(value => "'" + ContentKey((Guid)value.Value) + "'")) + "))";
            default:
                throw new ArgumentException("Only admitted LanceDB native predicates are supported.");
        }
    }

    private static string Field(CosmicQueryPath path, Type type)
    {
        if (path.IsMetadata)
            return (type == typeof(string) ? "s" : type == typeof(long) ? "i" : "b") + LanceDbContent.Path(path.Segments);
        return path.Segments.Single() switch
        {
            "Name" => "Fn",
            "Description" => "Fd",
            _ => throw new ArgumentException("LanceDB CQL field is not admitted.")
        };
    }

    // Each token starts after "|" and its field ends at "=", neither of which occurs inside a field or a value.
    private static string Like(string field, string valuePrefix) => "(value LIKE '%|" + field + "=" + valuePrefix + "%')";

    private static string Match(CosmicQueryStringMatch match)
    {
        var field = Field(match.Path, typeof(string));
        var operand = LanceDbContent.Bytes(match.Value);
        if (match.Operator == CosmicQueryStringOperator.StartsWith) return Like(field, "h" + operand);
        // Contains and ends-with must stay inside one token; "g" never occurs in hex digits, so matches align on bytes.
        const string bytes = "(g[0-9A-F]{2})*";
        var tail = match.Operator == CosmicQueryStringOperator.EndsWith ? "[|]" : bytes + "[|]";
        return "(regexp_match(value, '[|]" + field.Replace(".", "[.]") + "=h" + bytes + operand + tail + "'))";
    }

    private static string Comparison(CosmicQueryComparison comparison)
    {
        var literal = comparison.Literal.Value;
        if (comparison.Literal.Kind == CosmicQueryScalarKind.Null)
            throw new ArgumentException("LanceDB CQL null literals are not admitted.");
        var operation = comparison.Operator;
        var equality = operation == CosmicQueryComparisonOperator.Equal || operation == CosmicQueryComparisonOperator.NotEqual;
        if (!comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id")
        {
            if (!equality || literal is not Guid id) throw new ArgumentException("LanceDB CQL identities support equality only.");
            var same = "(key = '" + ContentKey(id) + "')";
            return operation == CosmicQueryComparisonOperator.Equal ? same : "(NOT " + same + ")";
        }

        if (literal is string text)
        {
            if (!equality) throw new ArgumentException("LanceDB CQL orders numbers only.");
            var equal = Like(Field(comparison.Path, typeof(string)), LanceDbContent.Text(text) + "|");
            return operation == CosmicQueryComparisonOperator.Equal ? equal : "(NOT " + equal + ")";
        }

        if (comparison.Path.IsMetadata && literal is bool flag)
        {
            if (!equality) throw new ArgumentException("LanceDB CQL orders numbers only.");
            var field = Field(comparison.Path, typeof(bool));
            var equal = Like(field, (flag ? "1" : "0") + "|");
            return operation == CosmicQueryComparisonOperator.Equal ? equal : "(" + Like(field, "") + " AND NOT " + equal + ")";
        }

        if (!comparison.Path.IsMetadata || literal is not long number)
            throw new ArgumentException("LanceDB CQL literal type is not admitted.");
        var key = Field(comparison.Path, typeof(long));
        var digits = LanceDbContent.Number(number);
        var exact = Like(key, digits + "|");

        // A value is greater when, at the first differing binary digit, it has 1 where the operand has 0.
        string Beyond(char own, char other)
        {
            var terms = Enumerable.Range(0, digits.Length).Where(index => digits[index] == own)
                .Select(index => Like(key, digits.Substring(0, index) + other)).ToArray();
            return terms.Length == 0 ? False : "(" + string.Join(" OR ", terms) + ")";
        }

        return operation switch
        {
            CosmicQueryComparisonOperator.Equal => exact,
            CosmicQueryComparisonOperator.NotEqual => "(" + Like(key, "") + " AND NOT " + exact + ")",
            CosmicQueryComparisonOperator.GreaterThan => Beyond('0', '1'),
            CosmicQueryComparisonOperator.GreaterThanOrEqual => "(" + Beyond('0', '1') + " OR " + exact + ")",
            CosmicQueryComparisonOperator.LessThan => Beyond('1', '0'),
            CosmicQueryComparisonOperator.LessThanOrEqual => "(" + Beyond('1', '0') + " OR " + exact + ")",
            _ => throw new ArgumentException("LanceDB CQL comparison is not admitted.")
        };
    }
}

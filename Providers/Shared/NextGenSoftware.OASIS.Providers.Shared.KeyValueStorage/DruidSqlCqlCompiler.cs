using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>
/// COSMIC CQL breadth over an append-only Druid key-value datasource (rows k, v, d, __time; newest row per key wins).
/// Typing is decided by <c>JSON_QUERY</c>, which returns raw JSON text (strings keep their quotes, numbers and booleans are
/// bare, a missing path is NULL), because <c>JSON_VALUE</c> coerces: <c>RETURNING BIGINT</c> truncates doubles and parses
/// numeric strings. Evidence: Scripts/TestHosts/druid_cql_probe.py on Druid 39. Literals are validated and inlined; ordering
/// and paging happen after the rows are decoded (Druid cannot order a plain scan by a non-time column).
/// </summary>
public static class DruidSqlCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] EqualityOnly = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual,
        CosmicQueryComparisonOperator.GreaterThan, CosmicQueryComparisonOperator.GreaterThanOrEqual, CosmicQueryComparisonOperator.LessThan, CosmicQueryComparisonOperator.LessThanOrEqual };
    private static readonly CosmicQueryStringOperator[] StringOperations = { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };
    private static readonly Regex Label = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or | CosmicQueryFeatures.Not |
        CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata | CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith |
        CosmicQueryFeatures.StringEndsWith | CosmicQueryFeatures.Ordering,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), EqualityOnly, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), EqualityOnly, StringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), EqualityOnly, StringOperations, supportsOrdering: true)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), EqualityOnly, StringOperations),
            new CosmicQueryMetadataCapability(typeof(long), AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool), EqualityOnly)
        });

    private static string Quote(string value)
    {
        if (value.Contains('\0')) throw new ArgumentException("Strings cannot contain NUL.");
        return "'" + value.Replace("'", "''") + "'";
    }

    private static string LikeLiteral(string value) => Quote(value.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_"));

    /// <summary>The SELECT (k, v) over the latest live row per catalogue key whose document satisfies the predicates.</summary>
    public static OASISResult<string> Compile<T>(CosmicQuery<T> query, ProviderType authority, string datasource, Func<Guid, string> keyOf) where T : IHolon
    {
        OASISResult<string> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (query.ReadAccess?.Authority != authority) return Error("CQL_ACCESS_INVALID", "An explicit authorized catalogue is required.");
        var source = CosmicQuery<T>.Create(query.Scope).WithReadAccess(query.ReadAccess);
        if (source.IsError) return Error(source.ErrorCode, source.Message);
        var keys = BoundedIdentityCqlCompiler.Compile(source.Result, authority, authority);
        if (keys.IsError) return Error(keys.ErrorCode, keys.Message);
        if (datasource.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_'))) return Error("CQL_CAPABILITY_UNSUPPORTED", "Invalid datasource name.");
        try
        {
            const string Doc = "PARSE_JSON(v)";
            string PathOf(CosmicQueryPath path, int length)
            {
                var segments = (path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments) : path.Segments).Take(length).ToArray();
                if (segments.Any(segment => !Label.IsMatch(segment))) throw new ArgumentException("A JSON path label is not admitted.");
                return Quote("$." + string.Join(".", segments));
            }
            int Length(CosmicQueryPath path) => path.IsMetadata ? 1 + path.Segments.Count : path.Segments.Count;
            string Raw(CosmicQueryPath path) => "CAST(JSON_QUERY(" + Doc + "," + PathOf(path, Length(path)) + ") AS VARCHAR)";
            string Value(CosmicQueryPath path) => "JSON_VALUE(" + Doc + "," + PathOf(path, Length(path)) + ")";
            string Parents(CosmicQueryPath path)
                => string.Join(" AND ", Enumerable.Range(1, Length(path) - 1).Select(length => "CAST(JSON_QUERY(" + Doc + "," + PathOf(path, length) + ") AS VARCHAR) LIKE '{%'").DefaultIfEmpty("1=1"));
            string IsString(CosmicQueryPath path) => "(" + Parents(path) + " AND " + Raw(path) + " LIKE '\"%')";
            string Safe(string expression) => "(CASE WHEN " + expression + " THEN 1 ELSE 0 END)=1";
            string Symbol(CosmicQueryComparisonOperator operation) => operation switch {
                CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "<>",
                CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("Unknown CQL comparison operator.") };
            string Negate(string expression) => "(CASE WHEN " + expression + " THEN 1 ELSE 0 END)=0";
            string NonEmpty(string value) => value.Length == 0 ? throw new ArgumentException("An empty string operand is not admitted.") : value;
            string Predicate(CosmicQueryPredicate predicate)
            {
                switch (predicate)
                {
                    case CosmicQueryBoolean boolean: return boolean.Value ? "1=1" : "1=0";
                    case CosmicQueryLogical logical: return "(" + Safe(Predicate(logical.Left)) + (logical.IsAnd ? " AND " : " OR ") + Safe(Predicate(logical.Right)) + ")";
                    case CosmicQueryNot not: return Negate(Predicate(not.Operand));
                    case CosmicQueryComparison c when c.Literal.Kind == CosmicQueryScalarKind.Null: throw new ArgumentException("Null literals are not admitted.");
                    case CosmicQueryComparison c when !c.Path.IsMetadata && c.Path.Segments.Single() == "Id":
                        return "k" + (c.Operator == CosmicQueryComparisonOperator.NotEqual ? "<>" : "=") + Quote(keyOf((Guid)c.Literal.Value));
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(string):
                    {
                        var equal = "(" + IsString(c.Path) + " AND " + Value(c.Path) + "=" + Quote((string)c.Literal.Value) + ")";
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual ? Negate(equal) : equal;
                    }
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(long):
                    {
                        var guard = "(" + Parents(c.Path) + " AND REGEXP_LIKE(" + Raw(c.Path) + ",'^-?[0-9]{1,18}$'))";
                        var literal = ((long)c.Literal.Value).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        if (literal.TrimStart('-').Length > 18) throw new ArgumentException("A long literal beyond 18 digits is not admitted.");
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual
                            ? "(" + guard + " AND CAST(" + Value(c.Path) + " AS BIGINT)<>" + literal + ")"
                            : "(" + guard + " AND CAST(" + Value(c.Path) + " AS BIGINT)" + Symbol(c.Operator) + literal + ")";
                    }
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(bool):
                    {
                        var wanted = (bool)c.Literal.Value == (c.Operator == CosmicQueryComparisonOperator.Equal) ? "true" : "false";
                        return "(" + Parents(c.Path) + " AND " + Raw(c.Path) + "='" + wanted + "')";
                    }
                    case CosmicQueryStringMatch m:
                    {
                        var text = NonEmpty(m.Value);
                        var test = m.Operator switch {
                            CosmicQueryStringOperator.Contains => "STRPOS(" + Value(m.Path) + "," + Quote(text) + ")>0",
                            CosmicQueryStringOperator.StartsWith => Value(m.Path) + " LIKE " + LikeLiteral(text).Insert(LikeLiteral(text).Length - 1, "%") + " ESCAPE '!'",
                            CosmicQueryStringOperator.EndsWith => Value(m.Path) + " LIKE " + LikeLiteral(text).Insert(1, "%") + " ESCAPE '!'",
                            _ => throw new ArgumentException("Unknown CQL string operator.") };
                        return "(" + IsString(m.Path) + " AND " + test + ")";
                    }
                    case CosmicQueryMembership m when !m.Path.IsMetadata && m.Path.Segments.Single() == "Id":
                        return "k IN (" + string.Join(",", m.Values.Select(value => Quote(keyOf((Guid)value.Value)))) + ")";
                    default: throw new ArgumentException("Only admitted Druid SQL content predicates are supported.");
                }
            }
            var conditions = query.BusinessPredicates.Select(p => Safe(Predicate(p))).ToArray();
            if (keys.Result.Count == 0) return new("SELECT k, v FROM \"" + datasource + "\" WHERE 1=0");
            var keyList = string.Join(",", keys.Result.Select(id => Quote(keyOf(id))));
            return new("SELECT k, v FROM (SELECT k, LATEST_BY(v, __time, 4194304) AS v, LATEST_BY(d, __time, 8) AS d FROM \"" + datasource +
                "\" WHERE k IN (" + keyList + ") GROUP BY k) WHERE d='0'" + (conditions.Length == 0 ? "" : " AND " + string.Join(" AND ", conditions)));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

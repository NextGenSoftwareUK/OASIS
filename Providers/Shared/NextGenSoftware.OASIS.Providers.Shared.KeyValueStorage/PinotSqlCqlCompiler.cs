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

public sealed record PinotStatement(string Rows, string Latest);

/// <summary>
/// COSMIC CQL breadth over an append-only Pinot key-value table (rows k, v, d, s, ts; newest row per key wins).
/// Two broker queries: raw rows whose document satisfies the predicates, and the latest (s, d) per catalogue key; only rows
/// whose <c>s</c> equals the key's latest <c>s</c> and whose latest <c>d</c> is live survive. Evidence: Scripts/TestHosts/pinot_cql_probe.py.
/// <c>JSON_EXTRACT_SCALAR</c> returns text, so a string "10" and a number 10 are indistinguishable: metadata admits only string
/// equality with literals that cannot be a JSON number, boolean or null, and refuses long and boolean metadata.
/// Name and Description are always strings, so every string operation is exact. Pinot LIKE is case-insensitive, so
/// string operations use case-sensitive <c>REGEXP_LIKE</c> with every literal character escaped.
/// </summary>
public static class PinotSqlCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] EqualityOnly = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] StringOperations = { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };
    private static readonly Regex Label = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
    private static readonly Regex NumberLike = new("^[-+0-9.eE]+$", RegexOptions.CultureInvariant);
    private const string Missing = "__missing__";

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or | CosmicQueryFeatures.Not |
        CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata | CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith |
        CosmicQueryFeatures.StringEndsWith | CosmicQueryFeatures.Ordering,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), EqualityOnly, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), EqualityOnly, StringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), EqualityOnly, StringOperations, supportsOrdering: true)
        }, new[] { new CosmicQueryMetadataCapability(typeof(string), EqualityOnly) });

    private static string Quote(string value)
    {
        if (value.Contains('\0')) throw new ArgumentException("Strings cannot contain NUL.");
        return "'" + value.Replace("'", "''") + "'";
    }

    private static string Escaped(string value)
        => string.Concat(value.Select(c => char.IsAsciiLetterOrDigit(c) ? c.ToString() : c > 127 ? c.ToString() : "\\" + c));

    public static OASISResult<PinotStatement> Compile<T>(CosmicQuery<T> query, ProviderType authority, string table, Func<Guid, string> keyOf) where T : IHolon
    {
        OASISResult<PinotStatement> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (query.ReadAccess?.Authority != authority) return Error("CQL_ACCESS_INVALID", "An explicit authorized catalogue is required.");
        var source = CosmicQuery<T>.Create(query.Scope).WithReadAccess(query.ReadAccess);
        if (source.IsError) return Error(source.ErrorCode, source.Message);
        var keys = BoundedIdentityCqlCompiler.Compile(source.Result, authority, authority);
        if (keys.IsError) return Error(keys.ErrorCode, keys.Message);
        if (table.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_'))) return Error("CQL_CAPABILITY_UNSUPPORTED", "Invalid table name.");
        try
        {
            string Extract(CosmicQueryPath path)
            {
                var segments = path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments).ToArray() : path.Segments.ToArray();
                if (path.IsMetadata && path.Segments.Count != 1) throw new ArgumentException("Nested metadata paths are not admitted.");
                if (segments.Any(segment => !Label.IsMatch(segment))) throw new ArgumentException("A JSON path label is not admitted.");
                return "JSON_EXTRACT_SCALAR(v," + Quote("$." + string.Join(".", segments)) + ",'STRING'," + Quote(Missing) + ")";
            }
            string SafeString(string text, bool metadata)
            {
                if (text.Length == 0 || text == Missing) throw new ArgumentException("This string operand is not admitted.");
                if (metadata && (NumberLike.IsMatch(text) || text is "true" or "false" or "null"))
                    throw new ArgumentException("A metadata string that could be a JSON number, boolean or null is not admitted.");
                return text;
            }
            string Negate(string expression) => "(CASE WHEN " + expression + " THEN 1 ELSE 0 END)=0";
            string Safe(string expression) => "(CASE WHEN " + expression + " THEN 1 ELSE 0 END)=1";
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
                        var equal = Extract(c.Path) + "=" + Quote(SafeString((string)c.Literal.Value, c.Path.IsMetadata));
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual ? Negate(equal) : equal;
                    }
                    case CosmicQueryStringMatch m when !m.Path.IsMetadata:
                    {
                        var text = Escaped(SafeString(m.Value, false));
                        var pattern = m.Operator switch {
                            CosmicQueryStringOperator.Contains => text,
                            CosmicQueryStringOperator.StartsWith => "^" + text,
                            CosmicQueryStringOperator.EndsWith => text + "$",
                            _ => throw new ArgumentException("Unknown CQL string operator.") };
                        return "REGEXP_LIKE(" + Extract(m.Path) + "," + Quote(pattern) + ")";
                    }
                    case CosmicQueryMembership m when !m.Path.IsMetadata && m.Path.Segments.Single() == "Id":
                        return "k IN (" + string.Join(",", m.Values.Select(value => Quote(keyOf((Guid)value.Value)))) + ")";
                    default: throw new ArgumentException("Only admitted Pinot SQL content predicates are supported.");
                }
            }
            var conditions = query.BusinessPredicates.Select(p => Safe(Predicate(p))).ToArray();
            if (keys.Result.Count == 0) return new(new PinotStatement("", ""));
            var keyList = string.Join(",", keys.Result.Select(id => Quote(keyOf(id))));
            return new(new PinotStatement(
                "SELECT k, v, s FROM " + table + " WHERE k IN (" + keyList + ")" + (conditions.Length == 0 ? "" : " AND " + string.Join(" AND ", conditions)) + " LIMIT 1000000",
                "SELECT k, LASTWITHTIME(s, ts, 'STRING'), LASTWITHTIME(d, ts, 'STRING') FROM " + table + " WHERE k IN (" + keyList + ") GROUP BY k LIMIT 1000000"));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

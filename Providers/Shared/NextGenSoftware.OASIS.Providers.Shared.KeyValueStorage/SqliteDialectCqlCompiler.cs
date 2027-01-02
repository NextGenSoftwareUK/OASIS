using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>A typed positional argument of a compiled SQLite-dialect statement ("text" or "integer").</summary>
public sealed record SqliteCqlArgument(string Type, string Value);

/// <summary>Where holons live. The default is the relational <c>oasis_holons(id, data_json, is_deleted)</c> table; a
/// key-value store such as D1 names its table, key column, document column and key format instead.</summary>
public sealed record SqliteCqlTable(string Table, string KeyColumn, string Document, Func<Guid, string> KeyOf, string? DeletedExpression)
{
    public static SqliteCqlTable Holons { get; } = new("oasis_holons", "id", "data_json", id => id.ToString("D"), "is_deleted");
}

/// <summary>A parameterized SELECT of (id, data_json, is_deleted) plus its positional arguments.</summary>
public sealed record SqliteCqlStatement(string Sql, IReadOnlyList<SqliteCqlArgument> Arguments);

/// <summary>
/// COSMIC CQL breadth over a SQLite-dialect <c>oasis_holons(id TEXT, data_json TEXT, is_deleted INTEGER)</c> table:
/// Turso (libSQL), Cloudflare D1 and edge SQLite. Values are bound arguments; JSON paths are validated labels.
/// Types are decided by <c>json_type</c> so a number never matches a string path, a boolean never matches a number
/// and a missing or wrong-typed value is false. Text compares ordinally (BINARY collation).
/// </summary>
public static class SqliteDialectCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual,
        CosmicQueryComparisonOperator.GreaterThan, CosmicQueryComparisonOperator.GreaterThanOrEqual, CosmicQueryComparisonOperator.LessThan, CosmicQueryComparisonOperator.LessThanOrEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And |
        CosmicQueryFeatures.Or | CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith |
        CosmicQueryFeatures.Ordering,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), new[] { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual },
                Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), AllComparisons, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool), new[] { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual })
        });

    /// <summary>Compile native predicates over an explicit authorized catalogue.</summary>
    /// <param name="fieldName">Maps a canonical field or the MetaData container to the stored JSON name (for example camelCase).</param>
    public static OASISResult<SqliteCqlStatement> Compile<T>(CosmicQuery<T> query, ProviderType authority, Func<string, string> fieldName, SqliteCqlTable? table = null) where T : IHolon
    {
        table ??= SqliteCqlTable.Holons;
        OASISResult<SqliteCqlStatement> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit authorized catalogue is required.");
        var source = CosmicQuery<T>.Create(query.Scope).WithReadAccess(query.ReadAccess);
        if (source.IsError) return Error(source.ErrorCode, source.Message);
        var keys = BoundedIdentityCqlCompiler.Compile(source.Result, authority, authority);
        if (keys.IsError) return Error(keys.ErrorCode, keys.Message);
        var args = new List<SqliteCqlArgument>();
        try
        {
            string Arg(string type, string value)
            {
                if (args.Count >= 900) throw new ArgumentException("The native parameter budget is exceeded.");
                args.Add(new(type, value));
                // D1 binds every parameter as text; an integer must be cast so it compares as a number.
                return type == "integer" ? "CAST(?" + args.Count + " AS INTEGER)" : "?" + args.Count;
            }
            string Label(string segment)
            {
                if (segment.Length == 0 || segment.Any(c => c is '"' or '\\' or '\0' || char.IsControl(c)))
                    throw new ArgumentException("A JSON path label is not admitted.");
                return "\"" + segment + "\"";
            }
            string PathText(CosmicQueryPath path, int length)
            {
                var segments = path.IsMetadata ? new[] { fieldName("MetaData") }.Concat(path.Segments).ToArray()
                    : new[] { fieldName(path.Segments.Single()) };
                return "$" + string.Concat(segments.Take(length).Select(segment => "." + Label(segment)));
            }
            int Length(CosmicQueryPath path) => path.IsMetadata ? 1 + path.Segments.Count : 1;
            string TypeOf(CosmicQueryPath path) => "json_type(" + table.Document + "," + Arg("text", PathText(path, Length(path))) + ")";
            string Extract(CosmicQueryPath path) => "json_extract(" + table.Document + "," + Arg("text", PathText(path, Length(path))) + ")";
            // Every parent of the leaf must be an object, matching COSMIC metadata path semantics.
            string Parents(CosmicQueryPath path)
            {
                var checks = new List<string> { "json_valid(" + table.Document + ")" };
                for (var length = 1; length < Length(path); length++)
                    checks.Add("json_type(" + table.Document + "," + Arg("text", PathText(path, length)) + ")='object'");
                return string.Join(" AND ", checks);
            }
            string Symbol(CosmicQueryComparisonOperator operation) => operation switch {
                CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual => "=",
                CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("Unknown CQL comparison operator.") };
            string Text(string value) { if (value.Contains('\0')) throw new ArgumentException("Strings cannot contain NUL."); return Arg("text", value); }
            string IsString(CosmicQueryPath path) => "(" + Parents(path) + " AND " + TypeOf(path) + "='text')";
            string StringComparison(CosmicQueryComparison comparison)
            {
                var value = "(" + IsString(comparison.Path) + " AND " + Extract(comparison.Path) + Symbol(comparison.Operator) + Text((string)comparison.Literal.Value) + ")";
                return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT COALESCE(" + value + ",0))" : value;
            }
            string StringMatch(CosmicQueryStringMatch match)
            {
                var text = Extract(match.Path);
                var test = match.Operator switch {
                    CosmicQueryStringOperator.Contains => "instr(" + text + "," + Text(match.Value) + ")>0",
                    CosmicQueryStringOperator.StartsWith => "substr(" + text + ",1,length(" + Text(match.Value) + "))=" + Text(match.Value),
                    CosmicQueryStringOperator.EndsWith => "(length(" + Text(match.Value) + ")=0 OR substr(" + text + ",-length(" + Text(match.Value) + "))=" + Text(match.Value) + ")",
                    _ => throw new ArgumentException("Unknown CQL string operator.") };
                return "(" + IsString(match.Path) + " AND " + test + ")";
            }
            string Int64Comparison(CosmicQueryComparison comparison)
            {
                // json_type 'integer' is an integral JSON number within Int64; doubles never match a long path.
                var guard = "(" + Parents(comparison.Path) + " AND " + TypeOf(comparison.Path) + "='integer')";
                var literal = Arg("integer", ((long)comparison.Literal.Value).ToString(System.Globalization.CultureInfo.InvariantCulture));
                return comparison.Operator == CosmicQueryComparisonOperator.NotEqual
                    ? "(" + guard + " AND " + Extract(comparison.Path) + "<>" + literal + ")"
                    : "(" + guard + " AND " + Extract(comparison.Path) + Symbol(comparison.Operator) + literal + ")";
            }
            string BooleanComparison(CosmicQueryComparison comparison)
            {
                var wanted = (bool)comparison.Literal.Value == (comparison.Operator == CosmicQueryComparisonOperator.Equal) ? "true" : "false";
                return "(" + Parents(comparison.Path) + " AND " + TypeOf(comparison.Path) + " IN ('true','false') AND " + TypeOf(comparison.Path) + "='" + wanted + "')";
            }
            string Predicate(CosmicQueryPredicate predicate) => predicate switch {
                CosmicQueryBoolean boolean => boolean.Value ? "1" : "0",
                CosmicQueryLogical logical => "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")",
                CosmicQueryNot not => "(NOT COALESCE(" + Predicate(not.Operand) + ",0))",
                CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null
                    => throw new ArgumentException("SQLite-dialect CQL null literals are not admitted."),
                CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(Guid) && !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id"
                    => table.KeyColumn + (comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "<>" : "=") + Arg("text", table.KeyOf((Guid)comparison.Literal.Value)),
                CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string) => StringComparison(comparison),
                CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long) => Int64Comparison(comparison),
                CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool) => BooleanComparison(comparison),
                CosmicQueryStringMatch match => StringMatch(match),
                CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id"
                    => table.KeyColumn + " IN (" + string.Join(",", membership.Values.Select(value => Arg("text", table.KeyOf((Guid)value.Value)))) + ")",
                _ => throw new ArgumentException("Only admitted SQLite-dialect native content predicates are supported.")
            };
            string Order(CosmicQueryOrdering ordering)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("SQLite-dialect CQL orders by declared fields only.");
                var field = ordering.Path.Segments.Single();
                // SQLite sorts NULL smallest: first ascending, last descending (CLR order). Ordinal text; id breaks ties.
                var key = field == "Id" ? table.KeyColumn : "(CASE WHEN " + IsString(ordering.Path) + " THEN " + Extract(ordering.Path) + " END)";
                return key + (ordering.Descending ? " DESC" : " ASC");
            }
            // Numbered parameters (?N) bind by index, so the SQL text order is independent of generation order.
            var conditions = query.BusinessPredicates.Select(Predicate).ToArray();
            var orders = query.Orderings.Select(Order).ToArray();
            var idList = string.Join(",", keys.Result.Select(id => Arg("text", table.KeyOf(id))));
            var take = Arg("integer", (query.Limit ?? keys.Result.Count).ToString(System.Globalization.CultureInfo.InvariantCulture));
            var skip = Arg("integer", query.Offset.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // A key-value store keeps the deletion flag inside the document.
            var deleted = table.DeletedExpression ?? "COALESCE(json_extract(" + table.Document + "," + Arg("text", "$." + Label(fieldName("IsDeleted"))) + "),0)";
            var sql = "SELECT " + table.KeyColumn + " AS id," + table.Document + " AS data_json," + deleted + " AS is_deleted FROM " + table.Table +
                " WHERE " + table.KeyColumn + " IN (" + idList + ") AND " + deleted + "=0" +
                (conditions.Length == 0 ? "" : " AND (" + string.Join(" AND ", conditions) + ")") +
                " ORDER BY " + string.Concat(orders.Select(order => order + ",")) + table.KeyColumn + " ASC LIMIT " + take + " OFFSET " + skip;
            return new(new SqliteCqlStatement(sql, args.ToArray()));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Npgsql;
using NpgsqlTypes;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>Bind shared bounded-key algebra to this exact storage authority.</summary>
public static class PostgreSqlCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual, CosmicQueryComparisonOperator.GreaterThan, CosmicQueryComparisonOperator.GreaterThanOrEqual, CosmicQueryComparisonOperator.LessThan, CosmicQueryComparisonOperator.LessThanOrEqual };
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

    // PostgreSQL-compatible products retain their previously admitted identity-only
    // scope. New content semantics require independent provider proof.
    // TimescaleDB (PostgreSQL extension) Neon, Fly Managed Postgres, Nile, pgvector and CockroachDB prove content semantics in their own native journeys.
    public static CosmicQueryCapabilities CapabilitiesFor(ProviderType authority)
        => authority is ProviderType.PostgreSQLOASIS or ProviderType.TimescaleDBOASIS or ProviderType.NeonOASIS or ProviderType.FlyIOOASIS or ProviderType.NileOASIS or ProviderType.PgVectorOASIS or ProviderType.CockroachDBOASIS or ProviderType.XataOASIS
            ? Capabilities : BoundedIdentityCqlCompiler.Capabilities;

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.PostgreSQLOASIS);
    /// <summary>Compile native predicates over an explicit authorized catalogue.
    /// Values and JSON path segments are parameters; no stored rows are filtered in managed code.</summary>
    public static OASISResult<NpgsqlCommand> CompileNative<T>(CosmicQuery<T> query, ProviderType authority, ProviderType requiredAuthority = ProviderType.PostgreSQLOASIS, PostgreSqlCqlTable table = null) where T : IHolon
    {
        table ??= PostgreSqlCqlTable.Standard;
        OASISResult<NpgsqlCommand> Error(string code, string message) => new() {
            IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = CapabilitiesFor(requiredAuthority).Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != requiredAuthority || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit PostgreSQL-authorized catalogue is required.");
        var source = CosmicQuery<T>.Create(query.Scope).WithReadAccess(query.ReadAccess);
        if (source.IsError) return Error(source.ErrorCode, source.Message);
        var keys = BoundedIdentityCqlCompiler.Compile(source.Result, authority, requiredAuthority);
        if (keys.IsError) return Error(keys.ErrorCode, keys.Message);
        var command = new NpgsqlCommand();
        try {
            var number = 0;
            string Parameter(object value, NpgsqlDbType type) {
                if (++number > 1024) throw new ArgumentException("The native parameter budget is exceeded.");
                var name = "cql" + number;
                command.Parameters.AddWithValue(name, type, value);
                return "@" + name;
            }
            string Json(CosmicQueryPath path) {
                var segments = path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments).ToArray() : path.Segments.ToArray();
                if (segments.Any(segment => segment.Contains('\0')))
                    throw new ArgumentException("PostgreSQL JSON paths cannot contain NUL.");
                var value = "(" + table.Document + " #> " + Parameter(segments, NpgsqlDbType.Array | NpgsqlDbType.Text) + ")";
                // A numeric dictionary key must never index a JSON array. Every
                // parent is an object, matching COSMIC metadata path semantics.
                var parents = new List<string> { "jsonb_typeof(" + table.Document + ")='object'" };
                for (var length = 1; length < segments.Length; length++)
                    parents.Add("jsonb_typeof(" + table.Document + " #> " +
                        Parameter(segments.Take(length).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text) + ")='object'");
                return "(CASE WHEN " + string.Join(" AND ", parents) + " THEN " + value + " ELSE NULL END)";
            }
            string Symbol(CosmicQueryComparisonOperator operation) => operation switch {
                CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "=",
                CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("Unknown CQL comparison operator.") };
            string Text(CosmicQueryPath path) => "((" + Json(path) + " #>> '{}') COLLATE \"C\")";
            string StringLiteral(string value) {
                if (value.Contains('\0')) throw new ArgumentException("PostgreSQL strings cannot contain NUL.");
                return Parameter(value, NpgsqlDbType.Text) + " COLLATE \"C\"";
            }
            string IsString(CosmicQueryPath path) => "jsonb_typeof(" + Json(path) + ")='string'";
            // Ordinal (byte-wise C collation) comparison; a missing or wrong-typed value is false.
            string StringComparison(CosmicQueryComparison comparison) {
                var value = "(" + IsString(comparison.Path) + " AND " + Text(comparison.Path) + Symbol(comparison.Operator) + StringLiteral((string)comparison.Literal.Value) + ")";
                if (comparison.Operator != CosmicQueryComparisonOperator.NotEqual) return value;
                // CLR string inequality is the complement of equality (null and absent are unequal).
                return "(NOT COALESCE(" + value + ",FALSE))";
            }
            string StringMatch(CosmicQueryStringMatch match) {
                if (match.Value.Contains('\0')) throw new ArgumentException("PostgreSQL strings cannot contain NUL.");
                var text = Text(match.Path); var parameter = Parameter(match.Value, NpgsqlDbType.Text);
                var test = match.Operator switch {
                    CosmicQueryStringOperator.Contains => "strpos(" + text + "," + parameter + ")>0",
                    CosmicQueryStringOperator.StartsWith => "left(" + text + ",char_length(" + parameter + "))=" + parameter + " COLLATE \"C\"",
                    CosmicQueryStringOperator.EndsWith => "right(" + text + ",char_length(" + parameter + "))=" + parameter + " COLLATE \"C\"",
                    _ => throw new ArgumentException("Unknown CQL string operator.") };
                return "(" + IsString(match.Path) + " AND " + test + ")";
            }
            string Int64Comparison(CosmicQueryComparison comparison) {
                var json = Json(comparison.Path);
                // An integral JSON number within Int64; doubles and numeric strings never match a long path.
                var guard = "(jsonb_typeof(" + json + ")='number' AND (" + json + ")::numeric=trunc((" + json + ")::numeric)" +
                    " AND (" + json + ")::numeric BETWEEN -9223372036854775808 AND 9223372036854775807)";
                var value = "(" + guard + " AND (" + json + ")::numeric" + Symbol(comparison.Operator) + Parameter((decimal)(long)comparison.Literal.Value, NpgsqlDbType.Numeric) + ")";
                return comparison.Operator == CosmicQueryComparisonOperator.NotEqual
                    ? "(" + guard + " AND NOT ((" + json + ")::numeric=" + Parameter((decimal)(long)comparison.Literal.Value, NpgsqlDbType.Numeric) + "))" : value;
            }
            string BooleanComparison(CosmicQueryComparison comparison) {
                var json = Json(comparison.Path);
                var equal = comparison.Operator == CosmicQueryComparisonOperator.Equal;
                return "(jsonb_typeof(" + json + ")='boolean' AND (" + json + ")::boolean" + (equal ? "=" : "<>") +
                    Parameter((bool)comparison.Literal.Value, NpgsqlDbType.Boolean) + ")";
            }
            string Predicate(CosmicQueryPredicate predicate) => predicate switch {
                CosmicQueryBoolean boolean => boolean.Value ? "TRUE" : "FALSE",
                CosmicQueryLogical logical => "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")",
                CosmicQueryNot not => "(NOT COALESCE(" + Predicate(not.Operand) + ",FALSE))",
                CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null
                    => throw new ArgumentException("PostgreSQL CQL null literals are not admitted."),
                CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(Guid) && !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id"
                    => (comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "id<>" : "id=") + Parameter(comparison.Literal.Value, NpgsqlDbType.Uuid),
                CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string) => StringComparison(comparison),
                CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long) => Int64Comparison(comparison),
                CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(bool) => BooleanComparison(comparison),
                CosmicQueryStringMatch match => StringMatch(match),
                CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id"
                    => "id=ANY(" + Parameter(membership.Values.Select(value => (Guid)value.Value).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Uuid) + ")",
                _ => throw new ArgumentException("Only admitted PostgreSQL native content predicates are supported.")
            };
            string Order(CosmicQueryOrdering ordering) {
                if (ordering.Path.IsMetadata) throw new ArgumentException("PostgreSQL CQL orders by declared fields only.");
                var field = ordering.Path.Segments.Single();
                // NULL sorts first ascending (CLR/SQLite order); ordinal text; id is the final tie-break.
                var key = field == "Id" ? "id::text COLLATE \"C\"" : "(CASE WHEN " + IsString(ordering.Path) + " THEN " + Text(ordering.Path) + " END)";
                return key + (ordering.Descending ? " DESC NULLS LAST" : " ASC NULLS FIRST");
            }
            var conditions = query.BusinessPredicates.Select(Predicate).ToArray();
            command.CommandText = "SELECT id," + table.Payload + "," + table.Deleted + " FROM oasis_holons WHERE id=ANY(@ids) AND NOT " + table.Deleted +
                (conditions.Length == 0 ? "" : " AND (" + string.Join(" AND ", conditions) + ")") +
                " ORDER BY " + string.Concat(query.Orderings.Select(ordering => Order(ordering) + ",")) + "id::text COLLATE \"C\" LIMIT @take OFFSET @skip";
            command.Parameters.AddWithValue("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, keys.Result.ToArray());
            command.Parameters.AddWithValue("take", query.Limit ?? keys.Result.Count);
            command.Parameters.AddWithValue("skip", query.Offset);
            return new(command);
        }
        catch (ArgumentException error) {
            command.Dispose();
            return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message);
        }
    }

}

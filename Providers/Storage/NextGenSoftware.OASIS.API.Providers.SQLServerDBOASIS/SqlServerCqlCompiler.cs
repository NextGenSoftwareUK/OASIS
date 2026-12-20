using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Microsoft.Data.SqlClient;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS;

/// <summary>Bind shared bounded-key algebra to this exact storage authority.</summary>
public static class SqlServerCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual, CosmicQueryComparisonOperator.GreaterThan, CosmicQueryComparisonOperator.GreaterThanOrEqual, CosmicQueryComparisonOperator.LessThan, CosmicQueryComparisonOperator.LessThanOrEqual };
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And |
        CosmicQueryFeatures.Or | CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith |
        CosmicQueryFeatures.Ordering,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality, AllStringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality, AllStringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("IsPublic", typeof(bool), new[] { CosmicQueryComparisonOperator.Equal }),
            new CosmicQueryFieldCapability("CreatedByAvatarId", typeof(Guid), new[] { CosmicQueryComparisonOperator.Equal })
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.SQLServerDBOASIS);
    public sealed record NativeCommand(SqlCommand Command, int SourceCount);

    private static bool IsIdentity(CosmicQueryPath path) => !path.IsMetadata
        && path.Segments.Count == 1 && path.Segments[0] == "Id";

    /// <summary>One native command, restricted to the trusted catalogue or a bounded owner/public identity lookup.
    /// OPENJSON preserves full strings instead of JSON_VALUE's4000-character limit.</summary>
    public static OASISResult<NativeCommand> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeCommand> Error(string code, string message) => new() {
            IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        var access = query.ReadAccess;
        if (authority != ProviderType.SQLServerDBOASIS || access == null)
            return Error("CQL_ACCESS_INVALID", "An exact SQL Server read authority is required.");

        IReadOnlyList<Guid> keys;
        var ownerOrPublic = access.Authority == null;
        if (ownerOrPublic)
        {
            var ordinary = CosmicQueryReadAccess.OwnerOrPublic(access.ActorId);
            if (ordinary.IsError || !access.SamePolicy(ordinary.Result))
                return Error("CQL_ACCESS_INVALID", "SQL Server point reads require the exact owner/public visibility policy.");
            var predicates = query.BusinessPredicates.ToArray();
            CosmicQueryLiteral[] selectedIds = predicates.Length == 1 ? predicates[0] switch
            {
                CosmicQueryComparison c when IsIdentity(c.Path) && c.Operator == CosmicQueryComparisonOperator.Equal
                    => new[] { c.Literal },
                CosmicQueryMembership membership when IsIdentity(membership.Path) => membership.Values.ToArray(),
                _ => Array.Empty<CosmicQueryLiteral>()
            } : Array.Empty<CosmicQueryLiteral>();
            if (selectedIds.Length is < 1 or > 100 || selectedIds.Any(value =>
                value.Kind != CosmicQueryScalarKind.Guid || value.Value is not Guid id || id == Guid.Empty))
                return Error("CQL_CAPABILITY_UNSUPPORTED", "SQL Server point reads require one Id equality or IN of up to 100 identities.");
            keys = selectedIds.Select(value => (Guid)value.Value).Distinct().ToArray();
        }
        else
        {
            var source = CosmicQuery<T>.Create(query.Scope).WithReadAccess(access);
            if (source.IsError) return Error(source.ErrorCode, source.Message);
            var catalogue = BoundedIdentityCqlCompiler.Compile(source.Result, authority, ProviderType.SQLServerDBOASIS);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            keys = catalogue.Result;
        }
        var command = new SqlCommand();
        try {
            var number = 0;
            string Parameter(object value, SqlDbType type) {
                if (++number > 1024) throw new ArgumentException("The native parameter budget is exceeded.");
                var name = "@cql" + number;
                var parameter = command.Parameters.Add(name, type);
                if (type == SqlDbType.NVarChar) parameter.Size = -1;
                parameter.Value = value;
                return name;
            }
            const string binary = " COLLATE Latin1_General_100_BIN2";
            string Equal(string left, string right) => "(" + left + binary + "=" + right + binary +
                " AND DATALENGTH(" + left + ")=DATALENGTH(" + right + "))";
            string Symbol(CosmicQueryComparisonOperator operation) => operation switch {
                CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "=",
                CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("Unknown CQL comparison operator.") };
            string[] Segments(CosmicQueryPath path) {
                // The canonical SQL Server codec uses camelCase fields but preserves
                // dictionary keys. Each metadata parent must be an object, not an array.
                var segments = path.IsMetadata ? new[] { "metaData" }.Concat(path.Segments).ToArray()
                    : new[] { path.Segments.Single() switch
                    {
                        "Name" => "name",
                        "Description" => "description",
                        "IsPublic" => "isPublic",
                        "CreatedByAvatarId" => "createdByAvatarId",
                        _ => throw new ArgumentException("Unknown canonical SQL Server CQL field.")
                    } };
                if (segments.Any(segment => segment.Contains('\0')))
                    throw new ArgumentException("SQL Server metadata keys cannot contain NUL.");
                return segments;
            }
            // EXISTS over one OPENJSON leaf of an exact JSON type (1 string, 2 number, 3 boolean).
            string Leaf(CosmicQueryPath path, int jsonType, Func<string, string> test) {
                var segments = Segments(path);
                var alias = "j" + number + "_";
                var from = "OPENJSON(DataJson) AS " + alias + "0";
                var conditions = new List<string>();
                for (var index = 0; index < segments.Length; index++) {
                    var current = alias + index;
                    if (index != 0) {
                        var parent = alias + (index - 1);
                        from += " CROSS APPLY OPENJSON(CASE WHEN " + parent + ".[type]=5 THEN " + parent + ".[value] ELSE N'{}' END) AS " + current;
                    }
                    conditions.Add(Equal(current + ".[key]", Parameter(segments[index], SqlDbType.NVarChar)));
                }
                var last = alias + (segments.Length - 1);
                conditions.Add(last + ".[type]=" + jsonType);
                conditions.Add(test(last + ".[value]"));
                return "EXISTS (SELECT 1 FROM " + from + " WHERE " + string.Join(" AND ", conditions) + ")";
            }
            string Text(string value) {
                if (value.Contains('\0') || value.Length > 8000)
                    throw new ArgumentException("SQL Server text operands require at most8000 UTF16 units and cannot contain NUL.");
                return Parameter(value, SqlDbType.NVarChar);
            }
            string StringMatch(CosmicQueryStringMatch match) {
                var argument = Text(match.Value);
                return Leaf(match.Path, 1, value => match.Operator switch {
                    CosmicQueryStringOperator.Contains => "CHARINDEX(" + argument + binary + "," + value + binary + ")>0",
                    CosmicQueryStringOperator.StartsWith => Equal("LEFT(" + value + ",LEN(" + argument + "+N'x')-1)", argument),
                    CosmicQueryStringOperator.EndsWith => Equal("RIGHT(" + value + ",LEN(" + argument + "+N'x')-1)", argument),
                    _ => throw new ArgumentException("Unknown CQL string operator.") });
            }
            string Int64Comparison(CosmicQueryComparison comparison) {
                var literal = Parameter((long)comparison.Literal.Value, SqlDbType.BigInt);
                // An integral JSON number within Int64; doubles never match a long path.
                string Test(string value, string symbol) => "(" + value + " NOT LIKE N'%[.eE]%' AND TRY_CONVERT(bigint," + value + ") IS NOT NULL AND TRY_CONVERT(bigint," + value + ")" + symbol + literal + ")";
                return comparison.Operator == CosmicQueryComparisonOperator.NotEqual
                    ? Leaf(comparison.Path, 2, value => "(" + value + " NOT LIKE N'%[.eE]%' AND TRY_CONVERT(bigint," + value + ") IS NOT NULL AND TRY_CONVERT(bigint," + value + ")<>" + literal + ")")
                    : Leaf(comparison.Path, 2, value => Test(value, Symbol(comparison.Operator)));
            }
            string BooleanComparison(CosmicQueryComparison comparison) {
                var expected = ((bool)comparison.Literal.Value) == (comparison.Operator == CosmicQueryComparisonOperator.Equal);
                return Leaf(comparison.Path, 3, value => value + "=N'" + (expected ? "true" : "false") + "'");
            }
            string StringComparison(CosmicQueryComparison comparison) {
                var argument = Text((string)comparison.Literal.Value);
                var equal = Leaf(comparison.Path, 1, value => Equal(value, argument));
                // CLR string inequality is the complement of equality (null and absent are unequal).
                return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + equal + ")" : equal;
            }
            string GuidEquality(CosmicQueryPath path, Guid expected)
            {
                var argument = Parameter(expected, SqlDbType.UniqueIdentifier);
                return Leaf(path, 1, value => "DATALENGTH(" + value + ")=72 AND TRY_CONVERT(uniqueidentifier," + value + ")=" + argument);
            }
            string Predicate(CosmicQueryPredicate predicate) => predicate switch {
                CosmicQueryBoolean boolean => boolean.Value ? "1=1" : "1=0",
                CosmicQueryLogical logical => "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")",
                CosmicQueryNot not => "(NOT " + Predicate(not.Operand) + ")",
                CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null
                    => throw new ArgumentException("SQL Server CQL null literals are not admitted."),
                CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(Guid) && !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id"
                    => (comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "Id<>" : "Id=") + Parameter(comparison.Literal.Value, SqlDbType.UniqueIdentifier),
                CosmicQueryComparison comparison when !comparison.Path.IsMetadata &&
                    comparison.Path.ValueType == typeof(Guid) && comparison.Path.Segments.Single() == "CreatedByAvatarId"
                    => GuidEquality(comparison.Path, (Guid)comparison.Literal.Value),
                CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string) => StringComparison(comparison),
                CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType == typeof(long) => Int64Comparison(comparison),
                CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(bool) => BooleanComparison(comparison),
                CosmicQueryStringMatch match => StringMatch(match),
                CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id"
                    => membership.Values.Count == 0 ? "1=0" : "Id IN (" + string.Join(",", membership.Values.Select(value => Parameter(value.Value, SqlDbType.UniqueIdentifier))) + ")",
                _ => throw new ArgumentException("Only admitted SQL Server native content predicates are supported.")
            };
            string Order(CosmicQueryOrdering ordering) {
                if (ordering.Path.IsMetadata) throw new ArgumentException("SQL Server CQL orders by declared fields only.");
                var field = ordering.Path.Segments.Single();
                if (field == "Id") return "CONVERT(char(36),Id) COLLATE Latin1_General_100_BIN2" + (ordering.Descending ? " DESC" : " ASC");
                var key = "(SELECT TOP 1 [value] FROM OPENJSON(DataJson) WHERE [key]" + binary + "=" + Parameter(Segments(ordering.Path)[0], SqlDbType.NVarChar) + " AND [type]=1)";
                // NULL sorts first ascending (CLR/SQLite order); ordinal BIN2 text.
                return "CASE WHEN " + key + " IS NULL THEN 0 ELSE 1 END" + (ordering.Descending ? " DESC," : " ASC,") + key + binary + (ordering.Descending ? " DESC" : " ASC");
            }
            var conditions = query.BusinessPredicates.Select(Predicate).ToArray();
            var names = keys.Select((id, index) => "@id" + index).ToArray();
            var catalogue = names.Length == 0 ? "1=0" : "Id IN (" + string.Join(",", names) + ")";
            var visibility = ownerOrPublic
                ? " AND EXISTS (SELECT 1 FROM OPENJSON(DataJson) AS visibility WHERE " +
                    "(visibility.[key]" + binary + "=N'isPublic' AND visibility.[type]=3 AND visibility.[value]=N'true') OR " +
                    "(visibility.[key]" + binary + "=N'createdByAvatarId' AND visibility.[type]=1 AND DATALENGTH(visibility.[value])=72 AND " +
                    "TRY_CONVERT(uniqueidentifier,visibility.[value])=" + Parameter(access.ActorId, SqlDbType.UniqueIdentifier) + "))"
                : "";
            command.CommandText = "SELECT Id,DataJson,IsDeleted FROM OASISHolons WHERE (" + catalogue + ") AND IsDeleted=0" + visibility +
                (conditions.Length == 0 ? "" : " AND (" + string.Join(" AND ", conditions) + ")") +
                " ORDER BY " + string.Concat(query.Orderings.Select(ordering => Order(ordering) + ",")) + "CONVERT(char(36),Id) COLLATE Latin1_General_100_BIN2 OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
            for (var index = 0; index < names.Length; index++) command.Parameters.Add(names[index], SqlDbType.UniqueIdentifier).Value = keys[index];
            command.Parameters.Add("@take", SqlDbType.Int).Value = query.Limit ?? keys.Count;
            command.Parameters.Add("@skip", SqlDbType.Int).Value = query.Offset;
            return new(new NativeCommand(command, keys.Count));
        }
        catch (ArgumentException error) {
            command.Dispose();
            return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message);
        }
    }

}

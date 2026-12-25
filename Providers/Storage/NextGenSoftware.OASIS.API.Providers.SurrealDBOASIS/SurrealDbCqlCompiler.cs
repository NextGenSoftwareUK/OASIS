using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS;

/// <summary>Compile admitted CQL to one SurrealQL query over the typed content fields written beside each holon's
/// opaque DataJson (cql_name, cql_description, cql_deleted, cql_meta, cql_content_version). SurrealQL compares strings by
/// code point. MetaData scalars are written to cql_meta under a name per type, so typed comparisons never cross domains.
/// Every value is a query variable.</summary>
public static class SurrealDbCqlCompiler
{
    /// <summary>Version of the CQL content fields written beside DataJson.</summary>
    /// 2 added cql_meta.
    public const int ContentVersion = 2;
    private static readonly CosmicQueryComparisonOperator[] AllComparisons = (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator));
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Ordering | CosmicQueryFeatures.Metadata |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality, AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long), AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    private static string MetadataField(Type type, IEnumerable<string> segments)
        => (type == typeof(long) ? "n_" : type == typeof(bool) ? "b_" : "s_") + CqlMetadataScalars.EncodePath(segments);

    /// <summary>The cql_meta object for one stored record.</summary>
    public static Dictionary<string, object> MetadataFields(string dataJson)
    {
        using var document = JsonDocument.Parse(dataJson);
        return CqlMetadataScalars.Read(document.RootElement)
            .ToDictionary(scalar => MetadataField(scalar.Value.GetType(), scalar.Path), scalar => scalar.Value);
    }

    /// <summary>True only for text on SurrealDB 2 and 3: strings sort after numbers and before durations.</summary>
    private static string IsText(string field) => field + " >= \"\" AND " + field + " < 0s";

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.SurrealDBOASIS);

    public sealed record NativeSelection(string Where, string OrderBy, IReadOnlyDictionary<string, object?> Variables);

    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.SurrealDBOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit SurrealDB-authorized catalogue is required.");
        var variables = new Dictionary<string, object?>(StringComparer.Ordinal);
        string Bind(object value)
        {
            if (variables.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "cql" + variables.Count;
            variables[name] = value;
            return "$" + name;
        }
        string Field(CosmicQueryPath path)
        {
            if (path.IsMetadata) return "cql_meta." + MetadataField(path.ValueType, path.Segments);
            return path.Segments.Single() switch
            {
                "Name" => "cql_name",
                "Description" => "cql_description",
                _ => throw new ArgumentException("SurrealDB CQL field is not admitted.")
            };
        }
        string Literal(string value)
        {
            if (value.Contains('\0')) throw new ArgumentException("SurrealDB strings cannot contain NUL.");
            return Bind(value);
        }
        string Symbol(CosmicQueryComparisonOperator operation) => operation switch
        {
            CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "=",
            CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
            CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        // Every leaf is a strict boolean (NONE/NULL and non-strings are false) before NOT/AND/OR composition.
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "true" : "false";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(!" + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("SurrealDB CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                    var id = "(meta::id(id) = " + Bind(((Guid)comparison.Literal.Value).ToString("D")) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(!" + id + ")" : id;
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType != typeof(string):
                {
                    var field = Field(comparison.Path);
                    var symbol = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "!=" : Symbol(comparison.Operator);
                    // A missing or wrong-typed value matches no number or boolean comparison, including !=.
                    return "(" + field + " != NONE AND " + field + " " + symbol + " " + Bind(comparison.Literal.Value) + ")";
                }
                case CosmicQueryComparison comparison:
                {
                    var field = Field(comparison.Path);
                    var test = "(" + IsText(field) + " AND " + field + " " + Symbol(comparison.Operator) + " " + Literal((string)comparison.Literal.Value) + ")";
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(!" + test + ")" : test;
                }
                case CosmicQueryStringMatch match:
                {
                    var field = Field(match.Path);
                    var operand = Literal(match.Value);
                    var test = match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => "string::contains(" + field + ", " + operand + ")",
                        CosmicQueryStringOperator.StartsWith => "string::starts_with(" + field + ", " + operand + ")",
                        CosmicQueryStringOperator.EndsWith => "string::ends_with(" + field + ", " + operand + ")",
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    };
                    return "(" + IsText(field) + " AND " + test + ")";
                }
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                    return "(meta::id(id) IN " + Bind(membership.Values.Select(v => ((Guid)v.Value).ToString("D")).ToArray()) + ")";
                default:
                    throw new ArgumentException("Only admitted SurrealDB native predicates are supported.");
            }
        }
        try
        {
            var where = string.Join(" AND ", query.BusinessPredicates.Select(Predicate));
            var orders = new List<string>();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("SurrealDB CQL orders by declared fields only.");
                var name = ordering.Path.Segments.Single();
                orders.Add((name == "Id" ? "cql_key" : Field(ordering.Path)) + (ordering.Descending ? " DESC" : " ASC"));
            }
            orders.Add("cql_key ASC");
            return new(new NativeSelection(where.Length == 0 ? "true" : where, string.Join(", ", orders), variables));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

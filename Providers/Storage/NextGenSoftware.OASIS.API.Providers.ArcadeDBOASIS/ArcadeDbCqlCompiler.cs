using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS;

/// <summary>Compile admitted CQL to one ArcadeDB SQL query over typed content fields written beside each holon's
/// opaque <c>doc</c> string: cqlName, cqlDescription, cqlNameOrder/cqlDescriptionOrder ("0" for null, "1"+value, so
/// null sorts first and strings sort by Java UTF-16 code units, the CLR ordinal order), cqlDeleted, cqlMeta and
/// cqlVersion. MetaData scalars are written to the cqlMeta map under a name per type, so typed comparisons never cross
/// domains. Every value is a query parameter.</summary>
public static class ArcadeDbCqlCompiler
{
    /// <summary>Version of the CQL content fields written beside doc.</summary>
    /// 2 added cqlMeta.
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

    /// <summary>The typed content fields for one stored holon record.</summary>
    public static IReadOnlyDictionary<string, object?> ContentFields(string storedJson)
    {
        using var document = JsonDocument.Parse(storedJson);
        string? Text(string name) => document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        var name = Text("Name");
        var description = Text("Description");
        var deleted = document.RootElement.TryGetProperty("IsDeleted", out var flag) && flag.ValueKind == JsonValueKind.True;
        return new Dictionary<string, object?>
        {
            ["cqlName"] = name, ["cqlDescription"] = description,
            ["cqlNameOrder"] = name == null ? "0" : "1" + name, ["cqlDescriptionOrder"] = description == null ? "0" : "1" + description,
            ["cqlDeleted"] = deleted,
            ["cqlMeta"] = CqlMetadataScalars.Read(document.RootElement)
                .ToDictionary(scalar => MetadataField(scalar.Value.GetType(), scalar.Path), scalar => scalar.Value),
            ["cqlVersion"] = ContentVersion
        };
    }

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.ArcadeDBOASIS);

    public sealed record NativeSelection(string Where, string OrderBy, IReadOnlyDictionary<string, object> Parameters);

    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.ArcadeDBOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit ArcadeDB-authorized catalogue is required.");
        var parameters = new Dictionary<string, object>(StringComparer.Ordinal);
        string Bind(object value)
        {
            if (parameters.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "cql" + parameters.Count;
            parameters[name] = value;
            return ":" + name;
        }
        string Field(CosmicQueryPath path)
        {
            if (path.IsMetadata) return "cqlMeta." + MetadataField(path.ValueType, path.Segments);
            return path.Segments.Single() switch
            {
                "Name" => "cqlName",
                "Description" => "cqlDescription",
                _ => throw new ArgumentException("ArcadeDB CQL field is not admitted.")
            };
        }
        string Literal(string value)
        {
            if (value.Contains('\0')) throw new ArgumentException("ArcadeDB strings cannot contain NUL.");
            return Bind(value);
        }
        string Symbol(CosmicQueryComparisonOperator operation) => operation switch
        {
            CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "=",
            CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
            CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        // Every leaf is a strict boolean (a null field is false) before NOT/AND/OR composition.
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "(1 = 1)" : "(1 = 0)";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("ArcadeDB CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
                    var id = "(oasisId = " + Bind(((Guid)comparison.Literal.Value).ToString("D")) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + id + ")" : id;
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType != typeof(string):
                {
                    var field = Field(comparison.Path);
                    var symbol = comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "<>" : Symbol(comparison.Operator);
                    // A missing or wrong-typed value matches no number or boolean comparison, including !=.
                    return "(" + field + " IS NOT NULL AND " + field + " " + symbol + " " + Bind(comparison.Literal.Value) + ")";
                }
                case CosmicQueryComparison comparison:
                {
                    var field = Field(comparison.Path);
                    var test = "(" + field + " IS NOT NULL AND " + field + " " + Symbol(comparison.Operator) + " " + Literal((string)comparison.Literal.Value) + ")";
                    // CLR string inequality is the complement of equality (null is unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + test + ")" : test;
                }
                case CosmicQueryStringMatch match:
                {
                    var field = Field(match.Path);
                    var operand = Literal(match.Value);
                    var test = match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => field + ".indexOf(" + operand + ") >= 0",
                        CosmicQueryStringOperator.StartsWith => field + ".indexOf(" + operand + ") = 0",
                        CosmicQueryStringOperator.EndsWith => field + ".length() >= " + Bind(match.Value.Length) + " AND " + field + ".right(" + Bind(match.Value.Length) + ") = " + operand,
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    };
                    return "(" + field + " IS NOT NULL AND " + test + ")";
                }
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
                    return "(oasisId IN " + Bind(membership.Values.Select(v => ((Guid)v.Value).ToString("D")).ToArray()) + ")";
                default:
                    throw new ArgumentException("Only admitted ArcadeDB native predicates are supported.");
            }
        }
        try
        {
            var where = string.Join(" AND ", query.BusinessPredicates.Select(Predicate));
            var orders = new List<string>();
            foreach (var ordering in query.Orderings)
            {
                if (ordering.Path.IsMetadata) throw new ArgumentException("ArcadeDB CQL orders by declared fields only.");
                var name = ordering.Path.Segments.Single();
                orders.Add((name == "Id" ? "oasisId" : Field(ordering.Path) + "Order") + (ordering.Descending ? " DESC" : " ASC"));
            }
            orders.Add("oasisId ASC");
            return new(new NativeSelection(where.Length == 0 ? "(1 = 1)" : where, string.Join(", ", orders), parameters));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

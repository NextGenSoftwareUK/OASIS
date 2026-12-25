using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS;

/// <summary>Bind shared bounded-key algebra to this exact storage authority.</summary>
public static class RavenDbCqlCompiler
{
    /// <summary>Version of the CQL content fields written beside DataJson.</summary>
    /// 2 added CqlMeta.
    public const int ContentVersion = 2;

    public static CosmicQueryCapabilities Capabilities => ContentCapabilities;

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.RavenDBOASIS);

    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };

    /// <summary>Content capabilities: exact() equality and prefix/suffix over the typed CqlName/CqlDescription fields and
    /// text metadata, and comparisons over whole-number and true/false metadata in CqlMeta (one name per type).
    /// Contains (analyzed search) and ordering (lower-cased index terms) stay refused.</summary>
    public static CosmicQueryCapabilities ContentCapabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality, new[] { CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith }),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality, new[] { CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith })
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), Equality, new[] { CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith }),
            new CosmicQueryMetadataCapability(typeof(long), (CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator))),
            new CosmicQueryMetadataCapability(typeof(bool), Equality)
        });

    private static string MetadataField(Type type, IEnumerable<string> segments)
        => (type == typeof(long) ? "n_" : type == typeof(bool) ? "b_" : "s_") + CqlMetadataScalars.EncodePath(segments);

    /// <summary>The CqlMeta object for one stored record.</summary>
    public static Dictionary<string, object> MetadataFields(string dataJson)
    {
        using var document = JsonDocument.Parse(dataJson);
        return CqlMetadataScalars.Read(document.RootElement)
            .ToDictionary(scalar => MetadataField(scalar.Value.GetType(), scalar.Path), scalar => scalar.Value);
    }

    public sealed record NativeSelection(string Where, IReadOnlyDictionary<string, object> Parameters);

    /// <summary>The RQL filter over HolonDocs; every value is a query parameter.</summary>
    public static OASISResult<NativeSelection> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = ContentCapabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.RavenDBOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit RavenDB-authorized catalogue is required.");
        var parameters = new Dictionary<string, object>(StringComparer.Ordinal);
        string Bind(object value)
        {
            if (parameters.Count >= 1024) throw new ArgumentException("The native parameter budget is exceeded.");
            var name = "cql" + parameters.Count;
            parameters[name] = value;
            return "$" + name;
        }
        string Field(CosmicQueryPath path) => path.IsMetadata ? "CqlMeta." + MetadataField(path.ValueType, path.Segments)
            : path.Segments[0] switch { "Name" => "CqlName", "Description" => "CqlDescription", _ => throw new ArgumentException("RavenDB CQL field is not admitted.") };
        string Literal(string value) => value.Contains('\0') ? throw new ArgumentException("RavenDB strings cannot contain NUL.") : Bind(value);
        string Not(string inner) => "(true and not (" + inner + "))";
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "true" : "(true and not true)";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " and " : " or ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return Not(Predicate(not.Operand));
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("RavenDB CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments[0] == "Id":
                    var id = "(id() = " + Bind("OasisHolons/" + ((Guid)comparison.Literal.Value).ToString("D")) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? Not(id) : id;
                case CosmicQueryComparison comparison when comparison.Path.IsMetadata && comparison.Path.ValueType != typeof(string):
                    var field = Field(comparison.Path);
                    // A missing or wrong-typed value matches no number or boolean comparison, including !=.
                    var symbol = comparison.Operator switch
                    {
                        CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                        CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                        _ => "="
                    };
                    var test = field + " " + symbol + " " + Bind(comparison.Literal.Value);
                    return "(exists(" + field + ") and " + (comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? Not(test) : "(" + test + ")") + ")";
                case CosmicQueryComparison comparison:
                    // exact() compares case-sensitively; inequality is the complement (null and absent are unequal).
                    var equal = "exact(" + Field(comparison.Path) + " = " + Literal((string)comparison.Literal.Value) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? Not(equal) : equal;
                case CosmicQueryStringMatch match:
                    var function = match.Operator == CosmicQueryStringOperator.StartsWith ? "startsWith" : match.Operator == CosmicQueryStringOperator.EndsWith ? "endsWith"
                        : throw new ArgumentException("RavenDB Contains uses analyzed search and is not admitted.");
                    return "exact(" + function + "(" + Field(match.Path) + ", " + Literal(match.Value) + "))";
                case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments[0] == "Id":
                    return "(id() in (" + Bind(membership.Values.Select(v => "OasisHolons/" + ((Guid)v.Value).ToString("D")).ToArray()) + "))";
                default:
                    throw new ArgumentException("Only admitted RavenDB native predicates are supported.");
            }
        }
        try
        {
            if (query.Orderings.Count != 0) throw new ArgumentException("RavenDB sorts on lower-cased index terms; CQL pages by identity only.");
            var where = string.Join(" and ", query.BusinessPredicates.Select(Predicate));
            return new(new NativeSelection(where.Length == 0 ? "true" : where, parameters));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

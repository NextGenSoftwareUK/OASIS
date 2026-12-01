using System;
using System.Collections.Generic;
using System.Linq;
using Amazon.DynamoDBv2.Model;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS;

/// <summary>Bind shared bounded identity selection to the two independently named Dynamo/AWS authorities
/// (BatchGetItem, never Scan), and compile content predicates to a PartiQL filter over the typed CQL attributes
/// (see <see cref="DynamoCqlContent"/>). Ordering, metadata and in-store paging are not admitted for content.</summary>
public static class DynamoCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] Equality = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
        CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith,
        new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), Equality, Array.Empty<CosmicQueryStringOperator>(), false),
            new CosmicQueryFieldCapability("Name", typeof(string), Equality, AllStringOperations),
            new CosmicQueryFieldCapability("Description", typeof(string), Equality, AllStringOperations)
        });

    /// <summary>A PartiQL filter with positional parameters.</summary>
    public sealed record NativeFilter(string Where, IReadOnlyList<AttributeValue> Parameters);

    public static OASISResult<NativeFilter> CompileNative<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<NativeFilter> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority is not (ProviderType.AWSOASIS or ProviderType.DynamoDBOASIS) || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit DynamoDB-authorized catalogue is required.");
        if (query.Orderings.Count != 0) return Error("CQL_CAPABILITY_UNSUPPORTED", "DynamoDB CQL content results follow catalogue order only.");
        var parameters = new List<AttributeValue>();
        string Bind(string value)
        {
            if (parameters.Count >= 512) throw new ArgumentException("The native parameter budget is exceeded.");
            parameters.Add(new AttributeValue { S = value }); return "?";
        }
        string Field(CosmicQueryPath path) => path.IsMetadata ? throw new ArgumentException("DynamoDB CQL metadata is not admitted.")
            : path.Segments.Single() switch { "Name" => "cql_name", "Description" => "cql_description", _ => throw new ArgumentException("DynamoDB CQL field is not admitted.") };
        string Present(string field) => field + " IS NOT MISSING";
        // Every leaf is two-valued (a missing attribute is false) before NOT/AND/OR composition.
        string Predicate(CosmicQueryPredicate predicate)
        {
            switch (predicate)
            {
                case CosmicQueryBoolean boolean: return boolean.Value ? "(id IS NOT MISSING)" : "(id IS MISSING)";
                case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Predicate(logical.Right) + ")";
                case CosmicQueryNot not: return "(NOT " + Predicate(not.Operand) + ")";
                case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                    throw new ArgumentException("DynamoDB CQL null literals are not admitted.");
                case CosmicQueryComparison comparison when comparison.Path.Segments.Single() == "Id":
                    var id = "(id = " + Bind(((Guid)comparison.Literal.Value).ToString()) + ")";
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + id + ")" : id;
                case CosmicQueryComparison comparison:
                {
                    var field = Field(comparison.Path);
                    var test = "(" + Present(field) + " AND " + field + " = " + Bind((string)comparison.Literal.Value) + ")";
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    return comparison.Operator == CosmicQueryComparisonOperator.NotEqual ? "(NOT " + test + ")" : test;
                }
                case CosmicQueryStringMatch match:
                {
                    var field = Field(match.Path);
                    // An empty operand matches every string; DynamoDB rejects empty function operands.
                    if (match.Value.Length == 0) return "(" + Present(field) + ")";
                    return "(" + Present(field) + " AND " + match.Operator switch
                    {
                        CosmicQueryStringOperator.Contains => "contains(" + field + ", " + Bind(match.Value) + ")",
                        CosmicQueryStringOperator.StartsWith => "begins_with(" + field + ", " + Bind(match.Value) + ")",
                        CosmicQueryStringOperator.EndsWith => "begins_with(" + field + "_rev, " + Bind(DynamoCqlContent.Reverse(match.Value)) + ")",
                        _ => throw new ArgumentException("Unknown CQL string operator.")
                    } + ")";
                }
                case CosmicQueryMembership membership:
                    return membership.Values.Count == 0 ? "(id IS MISSING)"
                        : "(id IN [" + string.Join(", ", membership.Values.Select(v => Bind(((Guid)v.Value).ToString()))) + "])";
                default:
                    throw new ArgumentException("Only admitted DynamoDB native predicates are supported.");
            }
        }
        try
        {
            var where = string.Join(" AND ", query.BusinessPredicates.Select(Predicate));
            return new(new NativeFilter(where.Length == 0 ? "(id IS NOT MISSING)" : where, parameters));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }

    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(
        CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        if (authority is not (ProviderType.AWSOASIS or ProviderType.DynamoDBOASIS))
            return new()
            {
                IsError = true,
                ErrorCount = 1,
                ErrorCode = "CQL_ACCESS_INVALID",
                Message = "Only an explicit DynamoDB or AWS authority is supported."
            };

        // One compiler owns predicate capture, catalogue intersection and bounds.
        // Changing an enum must not grant another provider access to this reader.
        return BoundedIdentityCqlCompiler.Compile(query, authority, authority);
    }
}

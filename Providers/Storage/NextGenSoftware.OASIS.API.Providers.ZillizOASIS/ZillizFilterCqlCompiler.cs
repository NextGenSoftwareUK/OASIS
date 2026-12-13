using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ZillizOASIS;

/// <summary>
/// COSMIC CQL breadth over a holon collection that carries the JSON field <c>doc_json</c> (a copy of the stored record).
/// Compiles typed predicates to Milvus JSON filter expressions. Milvus compares JSON numbers across int and float, so
/// long comparisons other than equality cannot be typed exactly and are refused; equality, strings and booleans are typed.
/// </summary>
internal static class ZillizFilterCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] EqualityOnly = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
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
            new CosmicQueryMetadataCapability(typeof(string), EqualityOnly),
            new CosmicQueryMetadataCapability(typeof(long), new[] { CosmicQueryComparisonOperator.Equal }),
            new CosmicQueryMetadataCapability(typeof(bool), EqualityOnly)
        });

    private static string Literal(string value)
    {
        if (value.Any(c => char.IsControl(c))) throw new ArgumentException("Control characters are not admitted.");
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    private static string LikeLiteral(string value, string prefix, string suffix)
    {
        if (value.Length == 0 || value.Any(c => char.IsControl(c) || c is '\\' or '"')) throw new ArgumentException("This string operand is not admitted in a pattern.");
        return "\"" + prefix + value.Replace("%", "\\\\%").Replace("_", "\\\\_") + suffix + "\"";
    }

    public static OASISResult<string> Compile<T>(CosmicQuery<T> query, ProviderType authority, IReadOnlyCollection<Guid> catalogue) where T : IHolon
    {
        OASISResult<string> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (query.ReadAccess?.Authority != authority) return Error("CQL_ACCESS_INVALID", "An explicit authorized catalogue is required.");
        try
        {
            string Path(CosmicQueryPath path)
            {
                var segments = path.IsMetadata ? new[] { "MetaData" }.Concat(path.Segments).ToArray() : path.Segments.ToArray();
                if (path.IsMetadata && path.Segments.Count != 1) throw new ArgumentException("Nested metadata paths are not admitted.");
                if (segments.Any(segment => !Label.IsMatch(segment))) throw new ArgumentException("A JSON path label is not admitted.");
                return "doc_json" + string.Concat(segments.Select(segment => "[\"" + segment + "\"]"));
            }
            string Predicate(CosmicQueryPredicate predicate)
            {
                switch (predicate)
                {
                    case CosmicQueryBoolean boolean: return boolean.Value ? "id != \"\"" : "id == \"\"";
                    case CosmicQueryLogical logical: return "(" + Predicate(logical.Left) + (logical.IsAnd ? " and " : " or ") + Predicate(logical.Right) + ")";
                    case CosmicQueryNot not: return "not (" + Predicate(not.Operand) + ")";
                    case CosmicQueryComparison c when c.Literal.Kind == CosmicQueryScalarKind.Null: throw new ArgumentException("Null literals are not admitted.");
                    case CosmicQueryComparison c when !c.Path.IsMetadata && c.Path.Segments.Single() == "Id":
                        return "id " + (c.Operator == CosmicQueryComparisonOperator.NotEqual ? "!=" : "==") + " " + Literal(((Guid)c.Literal.Value).ToString("D"));
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(string):
                    {
                        var equal = Path(c.Path) + " == " + Literal((string)c.Literal.Value);
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual ? "not (" + equal + ")" : equal;
                    }
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(bool):
                        return Path(c.Path) + " == " + (((bool)c.Literal.Value) == (c.Operator == CosmicQueryComparisonOperator.Equal) ? "true" : "false");
                    case CosmicQueryComparison c when c.Path.ValueType == typeof(long) && c.Operator == CosmicQueryComparisonOperator.Equal:
                        return Path(c.Path) + " == " + ((long)c.Literal.Value).ToString(CultureInfo.InvariantCulture);
                    case CosmicQueryStringMatch m when !m.Path.IsMetadata:
                        return Path(m.Path) + " like " + m.Operator switch {
                            CosmicQueryStringOperator.Contains => LikeLiteral(m.Value, "%", "%"),
                            CosmicQueryStringOperator.StartsWith => LikeLiteral(m.Value, "", "%"),
                            CosmicQueryStringOperator.EndsWith => LikeLiteral(m.Value, "%", ""),
                            _ => throw new ArgumentException("Unknown CQL string operator.") };
                    case CosmicQueryMembership m when !m.Path.IsMetadata && m.Path.Segments.Single() == "Id":
                        return m.Values.Count == 0 ? "id == \"\"" : "id in [" + string.Join(",", m.Values.Select(value => Literal(((Guid)value.Value).ToString("D")))) + "]";
                    default: throw new ArgumentException("Only admitted Milvus JSON predicates are supported.");
                }
            }
            if (catalogue.Count == 0) return new("id == \"\"");
            var parts = new List<string> { "id in [" + string.Join(",", catalogue.Select(id => Literal(id.ToString("D")))) + "]" };
            parts.AddRange(query.BusinessPredicates.Select(Predicate));
            return new(string.Join(" and ", parts.Select(part => "(" + part + ")")));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

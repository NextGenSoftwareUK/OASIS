using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS;

/// <summary>A PostgREST selection: the native filter and order query-string fragments (already URL-encoded).</summary>
public sealed record SupabaseNativeSelection(string Filter, string Order, IReadOnlyList<Guid> Ids);

/// <summary>
/// Compile COSMIC predicates into PostgREST filters over the additive columns created by
/// <c>Migrations/001_cql_breadth.sql</c> (<c>cql_name</c>, <c>cql_description</c> as C-collated text and
/// <c>cql_doc</c> as jsonb, all generated from <c>data_json</c>).
/// Only what PostgREST can evaluate exactly is advertised: it has no type test, so numeric ranges over metadata,
/// metadata string operators and ordering by metadata are not admitted. Complements are pushed down to the leaves
/// and made null-safe so NOT/!= keep the CLR meaning (a missing value is unequal).
/// </summary>
public static class SupabaseNativeCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons =
    {
        CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual, CosmicQueryComparisonOperator.GreaterThan,
        CosmicQueryComparisonOperator.GreaterThanOrEqual, CosmicQueryComparisonOperator.LessThan, CosmicQueryComparisonOperator.LessThanOrEqual
    };
    private static readonly CosmicQueryStringOperator[] AllStringOperations =
        { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };

    public static CosmicQueryCapabilities Capabilities { get; } = new(
        CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And |
        CosmicQueryFeatures.Or | CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata |
        CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith |
        CosmicQueryFeatures.Ordering,
        new[]
        {
            new CosmicQueryFieldCapability("Id", typeof(Guid), new[] { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual },
                Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true),
            new CosmicQueryFieldCapability("Description", typeof(string), AllComparisons, AllStringOperations, supportsOrdering: true)
        },
        new[]
        {
            new CosmicQueryMetadataCapability(typeof(string), new[] { CosmicQueryComparisonOperator.Equal }),
            new CosmicQueryMetadataCapability(typeof(long), new[] { CosmicQueryComparisonOperator.Equal }),
            new CosmicQueryMetadataCapability(typeof(bool), new[] { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual })
        });

    public static OASISResult<SupabaseNativeSelection> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
    {
        OASISResult<SupabaseNativeSelection> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities.Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (authority != ProviderType.SupabaseOASIS || query.ReadAccess?.Authority != authority)
            return Error("CQL_ACCESS_INVALID", "An explicit Supabase-authorized catalogue is required.");
        var source = CosmicQuery<T>.Create(query.Scope).WithReadAccess(query.ReadAccess);
        if (source.IsError) return Error(source.ErrorCode, source.Message);
        var keys = BoundedIdentityCqlCompiler.Compile(source.Result, authority, ProviderType.SupabaseOASIS);
        if (keys.IsError) return Error(keys.ErrorCode, keys.Message);
        try
        {
            var parts = new List<string>
            {
                "is_deleted=eq.false",
                "id=in.(" + string.Join(",", keys.Result.Select(id => id.ToString("D"))) + ")"
            };
            var conditions = query.BusinessPredicates.Select(predicate => Predicate(predicate, negate: false)).ToArray();
            if (conditions.Length != 0)
                parts.Add("and=" + Uri.EscapeDataString("(" + string.Join(",", conditions) + ")"));
            var order = string.Concat(query.Orderings.Select(ordering => Order(ordering) + ",")) + "id.asc";
            return new(new SupabaseNativeSelection(string.Join("&", parts), "order=" + order, keys.Result));
        }
        catch (ArgumentException cause)
        {
            return Error("CQL_CAPABILITY_UNSUPPORTED", cause.Message);
        }
    }

    private static string Order(CosmicQueryOrdering ordering)
    {
        if (ordering.Path.IsMetadata)
            throw new ArgumentException("Supabase CQL orders by declared fields only.");
        // NULL sorts first ascending and last descending (CLR order); text is C-collated.
        return Column(ordering.Path.Segments.Single()) + (ordering.Descending ? ".desc.nullslast" : ".asc.nullsfirst");
    }

    private static string Column(string field) => field switch
    {
        "Id" => "id",
        "Name" => "cql_name",
        "Description" => "cql_description",
        _ => throw new ArgumentException("Unknown Supabase CQL field.")
    };

    // Group-syntax value: quote and escape so reserved characters never end the operand.
    private static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string Leaf(string column, string operation, string value) => column + "." + operation + "." + Quote(value);

    private static string Or(params string[] terms) => "or(" + string.Join(",", terms) + ")";
    private static string And(params string[] terms) => "and(" + string.Join(",", terms) + ")";

    private static string Predicate(CosmicQueryPredicate predicate, bool negate)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean:
                // id is never null, so these are the constants TRUE and FALSE.
                return boolean.Value != negate ? "id.not.is.null" : "id.is.null";
            case CosmicQueryLogical logical:
            {
                var left = Predicate(logical.Left, negate);
                var right = Predicate(logical.Right, negate);
                return logical.IsAnd != negate ? And(left, right) : Or(left, right);
            }
            case CosmicQueryNot not:
                return Predicate(not.Operand, !negate);
            case CosmicQueryComparison comparison when comparison.Literal.Kind == CosmicQueryScalarKind.Null:
                throw new ArgumentException("Supabase CQL null literals are not admitted.");
            case CosmicQueryComparison comparison when !comparison.Path.IsMetadata && comparison.Path.Segments.Single() == "Id":
            {
                var equal = comparison.Operator == CosmicQueryComparisonOperator.Equal;
                return Leaf("id", equal != negate ? "eq" : "neq", ((Guid)comparison.Literal.Value).ToString("D"));
            }
            case CosmicQueryComparison comparison when comparison.Path.ValueType == typeof(string) && !comparison.Path.IsMetadata:
                return StringComparison(Column(comparison.Path.Segments.Single()), comparison.Operator, (string)comparison.Literal.Value, negate);
            case CosmicQueryComparison comparison when comparison.Path.IsMetadata:
                return MetadataComparison(comparison, negate);
            case CosmicQueryStringMatch match when !match.Path.IsMetadata:
                return StringMatch(Column(match.Path.Segments.Single()), match.Operator, match.Value, negate);
            case CosmicQueryMembership membership when !membership.Path.IsMetadata && membership.Path.Segments.Single() == "Id":
            {
                var ids = membership.Values.Select(value => ((Guid)value.Value).ToString("D")).ToArray();
                if (ids.Length == 0) return negate ? "id.not.is.null" : "id.is.null";
                return "id." + (negate ? "not.in" : "in") + ".(" + string.Join(",", ids) + ")";
            }
            default:
                throw new ArgumentException("Only admitted Supabase native content predicates are supported.");
        }
    }

    private static string Text(string value)
    {
        if (value.Contains('\0'))
            throw new ArgumentException("PostgreSQL strings cannot contain NUL.");
        return value;
    }

    // Positive form is false for a missing value; the complement keeps missing rows (CLR unequal semantics).
    private static string StringComparison(string column, CosmicQueryComparisonOperator operation, string value, bool negate)
    {
        Text(value);
        // Positive operator, then complement when negating.
        var (positive, complement) = operation switch
        {
            CosmicQueryComparisonOperator.Equal => ("eq", "neq"),
            CosmicQueryComparisonOperator.NotEqual => ("neq", "eq"),
            CosmicQueryComparisonOperator.GreaterThan => ("gt", "lte"),
            CosmicQueryComparisonOperator.GreaterThanOrEqual => ("gte", "lt"),
            CosmicQueryComparisonOperator.LessThan => ("lt", "gte"),
            CosmicQueryComparisonOperator.LessThanOrEqual => ("lte", "gt"),
            _ => throw new ArgumentException("Unknown CQL comparison operator.")
        };
        // Inequality is the complement of equality, so a missing value is unequal (included).
        if (operation == CosmicQueryComparisonOperator.NotEqual)
            return negate ? Leaf(column, "eq", value) : Or(column + ".is.null", Leaf(column, "neq", value));
        return negate ? Or(column + ".is.null", Leaf(column, complement, value)) : Leaf(column, positive, value);
    }

    private static string StringMatch(string column, CosmicQueryStringOperator operation, string value, bool negate)
    {
        Text(value);
        if (value.Length == 0)
            return negate ? column + ".is.null" : column + ".not.is.null";
        if (operation == CosmicQueryStringOperator.StartsWith)
        {
            // Byte-wise (C collation) range: [prefix, next code point). No wildcard characters are involved.
            var upper = PrefixUpperBound(value);
            if (upper == null)
                return negate ? Or(column + ".is.null", Leaf(column, "lt", value)) : Leaf(column, "gte", value);
            return negate
                ? Or(column + ".is.null", Leaf(column, "lt", value), Leaf(column, "gte", upper))
                : And(Leaf(column, "gte", value), Leaf(column, "lt", upper));
        }
        // PostgREST turns every '*' into a LIKE wildcard and has no way to match a literal one.
        if (value.Contains('*'))
            throw new ArgumentException("Supabase CQL string operands for Contains/EndsWith cannot contain '*'.");
        var escaped = value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
        var pattern = operation == CosmicQueryStringOperator.Contains ? "*" + escaped + "*" : "*" + escaped;
        return negate
            ? Or(column + ".is.null", column + ".not.like." + Quote(pattern))
            : column + ".like." + Quote(pattern);
    }

    // Smallest string greater than every string that starts with prefix, or null when none exists.
    private static string? PrefixUpperBound(string prefix)
    {
        var points = new List<int>();
        for (var index = 0; index < prefix.Length; index += char.IsSurrogatePair(prefix, index) ? 2 : 1)
            points.Add(char.ConvertToUtf32(prefix, index));
        while (points.Count > 0)
        {
            var last = points[^1];
            if (last == 0x10FFFF) { points.RemoveAt(points.Count - 1); continue; }
            var next = last + 1;
            if (next == 0xD800) next = 0xE000; // skip surrogates
            points[^1] = next;
            var builder = new StringBuilder();
            foreach (var point in points) builder.Append(char.ConvertFromUtf32(point));
            return builder.ToString();
        }
        return null;
    }

    private static string MetadataComparison(CosmicQueryComparison comparison, bool negate)
    {
        var segments = comparison.Path.Segments;
        // Only plain identifiers: PostgREST reads digit segments as array indexes and reserves punctuation.
        foreach (var segment in segments)
            if (segment.Length == 0 || segment.Any(c => !(char.IsAsciiLetter(c) || c == '_' || char.IsAsciiDigit(c))) || segment.All(char.IsAsciiDigit))
                throw new ArgumentException("Supabase CQL metadata path segments must be identifiers (letters, digits, underscore) and not numeric.");
        var column = string.Join("->", new[] { "cql_doc", "metaData" }.Concat(segments));
        var type = comparison.Path.ValueType;
        string Literal(bool flip)
        {
            if (type == typeof(bool)) return ((bool)comparison.Literal.Value != flip) ? "true" : "false";
            if (type == typeof(long)) return ((long)comparison.Literal.Value).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return JsonSerializer.Serialize(Text((string)comparison.Literal.Value));
        }
        var notEqual = comparison.Operator == CosmicQueryComparisonOperator.NotEqual;
        if (type == typeof(bool))
        {
            // Booleans compare exactly in jsonb. A typed != means "a boolean that differs"; the complement of
            // either form keeps missing and mistyped values.
            var other = notEqual;  // != compares against the opposite boolean
            return negate
                ? Or(column + ".is.null", Leaf(column, "neq", Literal(other)))
                : Leaf(column, "eq", Literal(other));
        }
        // string/long: only Equal is admitted. Its complement keeps missing and mistyped values.
        return negate ? Or(column + ".is.null", Leaf(column, "neq", Literal(false))) : Leaf(column, "eq", Literal(false));
    }
}

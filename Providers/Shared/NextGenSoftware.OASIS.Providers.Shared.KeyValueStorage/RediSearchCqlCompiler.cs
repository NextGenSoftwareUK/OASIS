using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>What an FT.SEARCH engine can express exactly. Anything it cannot is refused, never approximated.</summary>
[Flags]
public enum RediSearchEngineFeatures { None = 0, SuffixAndInfix = 1 }

/// <summary>A compiled FT.SEARCH expression over the public-holon mirror, or <see cref="MatchesNothing"/>.</summary>
public sealed record RediSearchStatement(string Query, bool MatchesNothing);

/// <summary>
/// COSMIC CQL breadth over the public-holon RedisJSON mirror (Dragonfly, Valkey with valkey-search, Redis Stack).
/// Mirror document: {"q":1,"id":"&lt;N&gt;","n":"name","m":"&lt;keyLen&gt;:&lt;key&gt;&lt;s|b|l&gt;&lt;value&gt;" joined by the separator}.
/// Fields are case-sensitive TAGs with the separator <see cref="Separator"/>; a document whose values cannot be
/// represented exactly is mirrored with q=0 so a query can fail loudly instead of returning a wrong result.
/// FT.SEARCH only selects ids; ordering and paging happen after the canonical encrypted records are re-read.
/// </summary>
public static class RediSearchCqlCompiler
{
    public const char Separator = '\u001f';
    public const int MaxTagBytes = 128;
    private static readonly CosmicQueryComparisonOperator[] EqualityOnly = { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };

    public static CosmicQueryCapabilities Capabilities(RediSearchEngineFeatures engine)
    {
        var strings = new List<CosmicQueryStringOperator> { CosmicQueryStringOperator.StartsWith };
        var features = CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.Membership | CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
            CosmicQueryFeatures.Not | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.Ordering;
        if (engine.HasFlag(RediSearchEngineFeatures.SuffixAndInfix))
        {
            strings.Add(CosmicQueryStringOperator.Contains); strings.Add(CosmicQueryStringOperator.EndsWith);
            features |= CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringEndsWith;
        }
        return new(features, new[] {
            new CosmicQueryFieldCapability("Id", typeof(Guid), EqualityOnly, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true),
            new CosmicQueryFieldCapability("Name", typeof(string), EqualityOnly, strings.ToArray(), supportsOrdering: true)
        }, new[] {
            new CosmicQueryMetadataCapability(typeof(string), EqualityOnly, new[] { CosmicQueryStringOperator.StartsWith }),
            new CosmicQueryMetadataCapability(typeof(long), EqualityOnly),
            new CosmicQueryMetadataCapability(typeof(bool), EqualityOnly)
        });
    }

    /// <summary>Whether a value is exactly representable as one TAG (non-empty, short, no separator, no NUL).</summary>
    public static bool IsIndexable(string value)
        => !string.IsNullOrEmpty(value) && Encoding.UTF8.GetByteCount(value) <= MaxTagBytes && !value.Contains(Separator) && !value.Contains('\0');

    public static string MetadataTag(string key, char type, string value) => key.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + key + type + value;

    /// <summary>Backslash-escape everything that is not a letter, digit or underscore (TAG query syntax).</summary>
    public static string Escape(string value)
    {
        var text = new StringBuilder(value.Length * 2);
        foreach (var character in value)
        {
            if (!(char.IsLetterOrDigit(character) || character == '_' || character > 127)) text.Append('\\');
            text.Append(character);
        }
        return text.ToString();
    }

    public static OASISResult<RediSearchStatement> Compile<T>(CosmicQuery<T> query, ProviderType authority, RediSearchEngineFeatures engine) where T : IHolon
    {
        OASISResult<RediSearchStatement> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (query == null) return Error("CQL_CAPABILITY_UNSUPPORTED", "A captured query is required.");
        var admitted = Capabilities(engine).Admit(query);
        if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
        if (query.ReadAccess?.Authority != authority) return Error("CQL_ACCESS_INVALID", "An explicit authorized catalogue is required.");
        var source = CosmicQuery<T>.Create(query.Scope).WithReadAccess(query.ReadAccess);
        if (source.IsError) return Error(source.ErrorCode, source.Message);
        var keys = BoundedIdentityCqlCompiler.Compile(source.Result, authority, authority);
        if (keys.IsError) return Error(keys.ErrorCode, keys.Message);
        try
        {
            const string All = "*", None = "";
            static string Literal(string value)
            {
                if (!IsIndexable(value)) throw new ArgumentException("A search literal must be a non-empty indexable string.");
                return Escape(value);
            }
            string Tag(string field, string value) => "@" + field + ":{" + Literal(value) + "}";
            string Meta(CosmicQueryPath path, char type, string value)
            {
                if (path.Segments.Count != 1) throw new ArgumentException("Nested metadata paths are not admitted.");
                return "@m:{" + Escape(MetadataTag(path.Segments[0], type, value)) + "}";
            }
            string Negate(string inner) => inner == All ? None : inner == None ? All : "(-" + inner + ")";
            string And(string left, string right) => left == None || right == None ? None : left == All ? right : right == All ? left : "(" + left + " " + right + ")";
            string Or(string left, string right) => left == All || right == All ? All : left == None ? right : right == None ? left : "((" + left + ")|(" + right + "))";
            string Predicate(CosmicQueryPredicate predicate)
            {
                switch (predicate)
                {
                    case CosmicQueryBoolean boolean: return boolean.Value ? All : None;
                    case CosmicQueryLogical logical: return logical.IsAnd ? And(Predicate(logical.Left), Predicate(logical.Right)) : Or(Predicate(logical.Left), Predicate(logical.Right));
                    case CosmicQueryNot not: return Negate(Predicate(not.Operand));
                    case CosmicQueryComparison c when c.Literal.Kind == CosmicQueryScalarKind.Null: throw new ArgumentException("Null literals are not admitted.");
                    case CosmicQueryComparison c when !c.Path.IsMetadata && c.Path.Segments.Single() == "Id":
                    {
                        var match = "@id:{" + ((Guid)c.Literal.Value).ToString("N") + "}";
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual ? Negate(match) : match;
                    }
                    case CosmicQueryComparison c when !c.Path.IsMetadata && c.Path.Segments.Single() == "Name":
                    {
                        var match = Tag("n", (string)c.Literal.Value);
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual ? Negate(match) : match;
                    }
                    case CosmicQueryComparison c when c.Path.IsMetadata:
                    {
                        var match = c.Path.ValueType == typeof(string) ? Meta(c.Path, 's', Require((string)c.Literal.Value))
                            : c.Path.ValueType == typeof(bool) ? Meta(c.Path, 'b', (bool)c.Literal.Value ? "true" : "false")
                            : c.Path.ValueType == typeof(long) ? Meta(c.Path, 'l', ((long)c.Literal.Value).ToString(System.Globalization.CultureInfo.InvariantCulture))
                            : throw new ArgumentException("Unsupported metadata type.");
                        return c.Operator == CosmicQueryComparisonOperator.NotEqual ? Negate(match) : match;
                    }
                    case CosmicQueryStringMatch m when !m.Path.IsMetadata && m.Path.Segments.Single() == "Name":
                    {
                        if (!IsIndexable(m.Value) || Encoding.UTF8.GetByteCount(m.Value) < 2) throw new ArgumentException("A wildcard needs at least two indexable characters.");
                        var text = Escape(m.Value);
                        return m.Operator switch {
                            CosmicQueryStringOperator.StartsWith => "@n:{" + text + "*}",
                            CosmicQueryStringOperator.EndsWith => "@n:{*" + text + "}",
                            CosmicQueryStringOperator.Contains => "@n:{*" + text + "*}",
                            _ => throw new ArgumentException("Unknown CQL string operator.") };
                    }
                    case CosmicQueryStringMatch m when m.Path.IsMetadata && m.Operator == CosmicQueryStringOperator.StartsWith && m.Path.Segments.Count == 1:
                    {
                        if (!IsIndexable(m.Value) || Encoding.UTF8.GetByteCount(m.Value) < 2) throw new ArgumentException("A wildcard needs at least two indexable characters.");
                        return "@m:{" + Escape(MetadataTag(m.Path.Segments[0], 's', m.Value)) + "*}";
                    }
                    case CosmicQueryMembership m when !m.Path.IsMetadata && m.Path.Segments.Single() == "Id":
                        return "@id:{" + string.Join("|", m.Values.Select(value => ((Guid)value.Value).ToString("N"))) + "}";
                    default: throw new ArgumentException("Only admitted RediSearch content predicates are supported.");
                }
            }
            static string Require(string value) { if (!IsIndexable(value)) throw new ArgumentException("A search literal must be a non-empty indexable string."); return value; }
            var content = query.BusinessPredicates.Select(Predicate).Aggregate(All, And);
            if (content == None || keys.Result.Count == 0) return new(new RediSearchStatement("", true));
            var catalogue = "@id:{" + string.Join("|", keys.Result.Select(id => id.ToString("N"))) + "}";
            return new(new RediSearchStatement("@q:{1} " + catalogue + (content == All ? "" : " " + content), false));
        }
        catch (ArgumentException error) { return Error("CQL_CAPABILITY_UNSUPPORTED", error.Message); }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    // Indexed projection fields. The CQL predicate reads projection properties dynamically, which no index can answer.
    private static readonly string[] CqlSeekFields = { "ParentHolonId", "CreatedByAvatarId", "HolonType" };

    private static string CqlIndexName(string field) => "oasis_cql_projection_" + field.ToLowerInvariant();

    private async Task EnsureCqlQueryIndexesAsync()
    {
        using var session = _driver.AsyncSession();
        foreach (var field in CqlSeekFields)
            await (await session.RunAsync("CREATE INDEX " + CqlIndexName(field)
                + " IF NOT EXISTS FOR ()-[p:HAS_CQL_PROJECTION]-() ON (p.f_" + field + ")").ConfigureAwait(false))
                .ConsumeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// The one most selective conjunctive equality or membership, as a clause that lets an index choose the rows. It is
    /// implied by the full predicate, which still decides every row. Empty when nothing indexed is pinned.
    /// </summary>
    private static string CqlSeekClause(IEnumerable<CosmicQueryPredicate> predicates, NeoCqlTranslator translator)
    {
        static IEnumerable<CosmicQueryPredicate> Conjuncts(CosmicQueryPredicate node)
            => node is CosmicQueryLogical { IsAnd: true } both ? Conjuncts(both.Left).Concat(Conjuncts(both.Right)) : new[] { node };

        var pinned = new Dictionary<string, object[]>(StringComparer.Ordinal);
        foreach (var node in predicates.SelectMany(Conjuncts))
        {
            var (path, literals) = node switch
            {
                CosmicQueryComparison { Operator: CosmicQueryComparisonOperator.Equal } equal => (equal.Path, new[] { equal.Literal }),
                CosmicQueryMembership membership => (membership.Path, membership.Values.ToArray()),
                _ => (null, null)
            };
            if (path == null || path.IsMetadata || path.Segments.Count != 1 || literals.Length == 0
                || literals.Any(literal => literal.Kind == CosmicQueryScalarKind.Null)) continue;
            pinned[path.Segments[0]] = literals.Select(NeoCqlTranslator.Literal).ToArray();
        }

        // The stored holon Id and the projection strings are written in the same lower-case form as these literals.
        if (pinned.TryGetValue("Id", out var ids))
            return "WHERE h.Id IN " + translator.Bind(ids) + " ";
        foreach (var field in CqlSeekFields)
            if (pinned.TryGetValue(field, out var values))
                // The hint keeps small graphs from scanning the whole index and filtering it.
                return "MATCH (h)-[seek:HAS_CQL_PROJECTION]->(h) USING INDEX SEEK seek:HAS_CQL_PROJECTION(f_" + field + ") WHERE seek.f_" + field + " IN " + translator.Bind(values) + " ";
        return "";
    }
}

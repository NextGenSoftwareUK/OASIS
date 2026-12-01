using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Azure.Cosmos;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS.Infrastructure;

/// <summary>Pure re-admission and bounded native row command construction.</summary>
internal static class CosmosCqlRowCommand
{
    // Shared physical admission profile for the public native row executor.
    internal static CosmicQueryCapabilities Capabilities
    {
        get
        {
            var equality = new[] { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
            var fields = new List<CosmicQueryFieldCapability>();
            var stringOperations = new[] { CosmicQueryStringOperator.Contains, CosmicQueryStringOperator.StartsWith, CosmicQueryStringOperator.EndsWith };
            foreach (var name in new[] { "Name", "Description" })
                fields.Add(new(name, typeof(string), equality, stringOperations));
            foreach (var name in new[] { "IsActive", "IsPublic" })
                fields.Add(new(name, typeof(bool), equality));
            foreach (var name in new[] { "Id", "ParentHolonId", "VersionId", "PreviousVersionId", "CreatedByAvatarId", "ModifiedByAvatarId" })
                fields.Add(new(name, typeof(Guid), equality, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: name == "Id"));
            fields.Add(new("Version", typeof(int), Enum.GetValues<CosmicQueryComparisonOperator>(),
                Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true));
            return new CosmicQueryCapabilities(CosmicQueryFeatures.And | CosmicQueryFeatures.Or |
                CosmicQueryFeatures.Not | CosmicQueryFeatures.NullLiteral | CosmicQueryFeatures.BooleanConstant |
                CosmicQueryFeatures.Ordering | CosmicQueryFeatures.Paging | CosmicQueryFeatures.Metadata |
                CosmicQueryFeatures.MetadataExists | CosmicQueryFeatures.MetadataNull | CosmicQueryFeatures.Membership |
                CosmicQueryFeatures.StringContains | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith, fields.ToArray(),
                new[] {
                    new CosmicQueryMetadataCapability(typeof(string), equality, stringOperations),
                    new CosmicQueryMetadataCapability(typeof(bool), equality),
                    new CosmicQueryMetadataCapability(typeof(bool?), equality) });
        }
    }

    internal static QueryDefinition Compile<T>(CosmicQueryPlan<T> plan, int maximumResults) where T : IHolon
        => Compile(plan, maximumResults, _ => "*");

    internal static QueryDefinition Compile<T>(CosmicQueryPlan<T> plan, int maximumResults,
        Func<CosmosCqlPredicateSql, string> selection) where T : IHolon
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (maximumResults < 1 || maximumResults > 10000)
            throw new ArgumentOutOfRangeException(nameof(maximumResults));
        if (plan.Targets.Count != 1 || plan.Targets[0].Provider != ProviderType.AzureCosmosDBOASIS)
            throw new NotSupportedException("Cosmos CQL requires exactly its own admitted native target.");
        // A plan can originate with a more permissive adapter profile. Re-admit
        // against this physical executor's contract before constructing SQL.
        var admitted = Capabilities.AdmitPlan(plan);
        if (admitted.IsError) throw new NotSupportedException(admitted.Message);
        var query = plan.Query;
        var translator = new CosmosCqlPredicateSql();
        var predicate = query.Predicates.Count == 0 ? "true" :
            string.Join(" AND ", query.Predicates.Select(translator.Translate));
        var ordering = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var order in query.Orderings)
        {
            var name = order.Path.Segments.Single();
            if (!seen.Add(name)) continue; // A repeated key cannot resolve a tie.
            ordering.Add("c[\"" + name + "\"] " + (order.Descending ? "DESC" : "ASC"));
            if (name == "Id") break; // Canonical identities already establish a total order.
        }
        if (!seen.Contains("Id"))
            ordering.Add("c[\"Id\"] ASC");
        // One extra row exposes overflow instead of silently truncating a source
        // whose caller did not request a small enough window.
        var take = Math.Min(query.Limit ?? maximumResults + 1, maximumResults + 1);
        var sql = "SELECT " + selection(translator) + " FROM c WHERE " + predicate + " ORDER BY " + string.Join(", ", ordering) +
            " OFFSET @cqlOffset LIMIT @cqlLimit";
        return translator.BuildCommand(sql).WithParameter("@cqlOffset", query.Offset).WithParameter("@cqlLimit", take);
    }
}

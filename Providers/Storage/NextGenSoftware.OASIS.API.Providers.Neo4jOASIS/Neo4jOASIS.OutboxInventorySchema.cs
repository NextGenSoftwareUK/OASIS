using System.IO;
using System.Threading.Tasks;
using Neo4j.Driver;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    private const string OutboxTargetIndexShape = "type='RANGE' AND labelsOrTypes=['CosmicHolonOutbox'] AND properties=['TargetId']";
    // Holon point lookups by ProviderKey would otherwise scan every Holon node (audit DATA-22).
    private static async Task EnsureHolonProviderKeyIndexAsync(IAsyncSession session)
    {
        var row = await (await session.RunAsync("SHOW INDEXES YIELD type,labelsOrTypes,properties WHERE "
            + "type='RANGE' AND labelsOrTypes=['Holon'] AND properties=['ProviderKey'] RETURN count(*) AS count").ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
        if (row["count"].As<long>() > 0) return;
        await (await session.RunAsync("CREATE RANGE INDEX oasis_holon_provider_key IF NOT EXISTS FOR (h:Holon) ON (h.ProviderKey)")
            .ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
    }

    // Neo4j builds indexes online, so writes continue. A lookup against an index still populating fails, so wait.
    private static async Task EnsureHolonMetadataIndexAsync(IAsyncSession session)
    {
        if (await HasHolonMetadataIndexAsync(session).ConfigureAwait(false)) return;
        await (await session.RunAsync("CREATE FULLTEXT INDEX " + MetadataTokenIndexName + " IF NOT EXISTS "
            + "FOR (h:Holon) ON EACH [h.MetaLookupTokens] OPTIONS {indexConfig: "
            + "{`fulltext.analyzer`: 'whitespace', `fulltext.eventually_consistent`: false}}")
            .ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
        await (await session.RunAsync("CALL db.awaitIndex('" + MetadataTokenIndexName + "', 3600)")
            .ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
        // IF NOT EXISTS can encounter an existing name. Verify the actual index by shape.
        if (!await HasHolonMetadataIndexAsync(session).ConfigureAwait(false))
            throw new InvalidDataException("Neo4j requires the online holon metadata full-text index before activation.");
    }

    private static async Task<bool> HasHolonMetadataIndexAsync(IAsyncSession session)
    {
        var row = await (await session.RunAsync("SHOW INDEXES YIELD name,type,state,labelsOrTypes,properties,options WHERE name='"
            + MetadataTokenIndexName + "' AND type='FULLTEXT' AND state='ONLINE' AND labelsOrTypes=['Holon'] "
            + "AND properties=['MetaLookupTokens'] AND options.indexConfig['fulltext.analyzer']='whitespace' RETURN count(*) AS count")
            .ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
        return row["count"].As<long>() == 1;
    }

    private static async Task<bool> HasOutboxTargetOrderingIndexAsync(IAsyncSession session)
    {
        var row = await (await session.RunAsync("SHOW INDEXES YIELD type,state,labelsOrTypes,properties WHERE "
            + OutboxTargetIndexShape + " AND state='ONLINE' RETURN count(*) AS count").ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
        return row["count"].As<long>() > 0;
    }
    private static async Task EnsureOutboxTargetOrderingIndexAsync(IAsyncSession session)
    {
        if (await HasOutboxTargetOrderingIndexAsync(session).ConfigureAwait(false)) return;
        await (await session.RunAsync("CREATE RANGE INDEX oasis_cosmic_outbox_target_order IF NOT EXISTS "
            + "FOR (o:CosmicHolonOutbox) ON (o.TargetId)").ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
        // Resolve by actual shape, not the requested name: an equivalent index may
        // already have another name, and a name collision is not schema proof.
        var candidates = await (await session.RunAsync("SHOW INDEXES YIELD name,type,state,labelsOrTypes,properties WHERE "
            + OutboxTargetIndexShape + " RETURN name ORDER BY name LIMIT 1").ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
        if (candidates.Count != 1) throw new InvalidDataException("The required native outbox target-order index is missing or has the wrong shape.");
        await (await session.RunAsync("CALL db.awaitIndex($name,30)", new { name = candidates[0]["name"].As<string>() })
            .ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
        if (!await HasOutboxTargetOrderingIndexAsync(session).ConfigureAwait(false))
            throw new InvalidDataException("The required native outbox target-order index is not online.");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : IHolonReplicaRecordListing, IHolonReplicaRefillTarget
{
    // Every operation opens its own driver session, so a session here holds no state of its own.
    public IHolonReplicaRefillSession OpenRefillSession() => new RefillSession(this);

    private sealed class RefillSession(Neo4jOASIS store) : IHolonReplicaRefillSession
    {
        public Task<OASISResult<IHolon>> LoadHolonAsync(Guid id) => store.LoadHolonAsync(id, loadChildren: false);
        public Task<OASISResult<IEnumerable<IHolon>>> InitializeAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
            => store.InitializeBoundCommittedHolonReplicaAsync(request, expectedStorage, cancellationToken);
        public Task<OASISResult<IEnumerable<IHolon>>> RefreshAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage, Guid replacesVersionId, CancellationToken cancellationToken = default)
            => store.RefreshCommittedHolonReplicaAsync(request, expectedStorage, replacesVersionId, cancellationToken);
        public void Dispose() { }
    }

    /// <summary>A first copy written over a record still held at <paramref name="replacesVersionId"/>.</summary>
    private async Task<OASISResult<IEnumerable<IHolon>>> RefreshCommittedHolonReplicaAsync(CommittedHolonReplicaRequest request,
        CosmicStorageIdentity expectedStorage, Guid replacesVersionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expectedStorage);
        if (request == null || replacesVersionId == Guid.Empty || request.SourceConcreteTypes != null)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_WRITE_INVALID",
                Message = "A committed source snapshot without concrete types and the replaced version are required." };
        return ClassifyReplicaWrite(await ApplyReplicaWriteAsync(request, true, expectedStorage, cancellationToken,
            replacesVersionId).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after, int take, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var driver = _driver ?? throw new InvalidOperationException("Neo4j provider is not activated.");
        await using var session = driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read));
        var cursor = await session.RunAsync("MATCH (h:Holon) WHERE h.Id > $after RETURN h.Id AS id ORDER BY h.Id LIMIT $take",
            new { after = after == Guid.Empty ? string.Empty : after.ToString(), take = (long)take }).ConfigureAwait(false);
        return (await cursor.ToListAsync().ConfigureAwait(false))
            .Select(row => Guid.Parse(row["id"].As<string>())).ToList();
    }

    /// <summary>Whether this store still has a change of the record to deliver to <paramref name="destination"/>.</summary>
    private static async Task<bool> HasUnfinishedChangeAsync(IAsyncTransaction transaction, Guid id,
        Core.Enums.ProviderType destination)
    {
        var cursor = await transaction.RunAsync("MATCH (o:CosmicHolonOutbox) WHERE o.DeliveryState<>'Completed' "
            + "AND (o.TargetId=$unbound OR o.TargetId STARTS WITH $prefix) AND o.PayloadJson CONTAINS $id "
            + "RETURN o.TargetId AS target, o.PayloadJson AS payload",
            new { unbound = HolonReplicationRoutes.TargetId(destination),
                prefix = "hyperdrive-target-v2:" + destination + ":", id = id.ToString("D") }).ConfigureAwait(false);
        // The text match only narrows the rows read; a record is listed when the delivery writes it.
        while (await cursor.FetchAsync().ConfigureAwait(false))
            if (HolonDeliveryOrdering.Records(cursor.Current["payload"].As<string>(), cursor.Current["target"].As<string>())
                    .Contains(id)) return true;
        return false;
    }
}

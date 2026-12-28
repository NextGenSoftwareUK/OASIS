using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : IHolonPurgeProvider
{
    private static async Task RequireNotPurgedAsync(IAsyncQueryRunner transaction, string[] ids)
    {
        var found = await (await transaction.RunAsync("MATCH (p:CosmicPurgedHolon) WHERE p.HolonId IN $ids RETURN count(p) AS count",
            new { ids }).ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
        if (found["count"].As<long>() != 0)
            throw new StorageLifecycleConflictException("COSMIC_HOLON_PURGED: a purged holon id cannot be written again.");
    }

    public override async Task<HolonPurgeSubject> GetPurgeSubjectAsync(Guid holonId, CancellationToken cancellationToken)
    {
        var id = holonId.ToString();
        var result = await ExecuteOwnedNeoMutationAsync<HolonPurgeSubject>(async transaction =>
        {
            var found = await (await transaction.RunAsync("MATCH (h:Holon {Id:$id}) RETURN h", new { id }).ConfigureAwait(false))
                .ToListAsync().ConfigureAwait(false);
            var archived = await CountAsync(transaction, "MATCH (v:OasisRecordVersion {Kind:'Holon',RecordId:$id}) RETURN count(v) AS count", id).ConfigureAwait(false);
            var subject = new HolonPurgeSubject { Id = holonId, VersionCount = archived + found.Count, Exists = archived + found.Count > 0 };
            if (found.Count == 1)
            {
                var holon = await ReadPurgeRecordAsync(transaction, found[0]["h"].As<Neo4j.Driver.INode>(), cancellationToken).ConfigureAwait(false);
                subject.Holon = holon;
                subject.CreatedByAvatarId = holon.CreatedByAvatarId;
                subject.IsDeleted = holon.DeletedDate != DateTime.MinValue;
                subject.DeletedDate = holon.DeletedDate;
            }
            return (new OASISResult<HolonPurgeSubject> { Result = subject }, false);
        }).ConfigureAwait(false);
        return result.IsError ? throw new InvalidOperationException("The Neo4j purge subject could not be read.", result.Exception) : result.Result;
    }

    public override async Task<HolonPurgeStoreOutcome> PurgeHolonAsync(Guid holonId, CancellationToken cancellationToken)
    {
        var id = holonId.ToString();
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await ExecuteOwnedNeoMutationAsync<HolonPurgeStoreOutcome>(async transaction =>
                (new OASISResult<HolonPurgeStoreOutcome> { Result = await PurgeInTransactionAsync(transaction, holonId, cancellationToken).ConfigureAwait(false) }, true))
                .ConfigureAwait(false);
            // The exception stays out of the message: only its type, never stored content.
            return !result.IsError ? result.Result : new HolonPurgeStoreOutcome
            {
                Store = "Neo4jOASIS", State = HolonPurgeStoreState.NotPurged,
                Message = "The purge did not commit (" + (result.Exception?.GetType().Name ?? "unknown error") + "); run it again."
            };
        }
        finally { _lifecycleGate.Release(); }
    }

    private async Task<HolonPurgeStoreOutcome> PurgeInTransactionAsync(IAsyncTransaction transaction, Guid holonId, CancellationToken token)
    {
        var id = holonId.ToString();
        // MERGE first: it takes the same id lock every holon write takes.
        var node = (await (await transaction.RunAsync("MERGE (h:Holon {Id:$id}) ON CREATE SET h.__oasisPurgePlaceholder=true "
            + "SET h.__oasisHolonLock=true REMOVE h.__oasisHolonLock RETURN h", new { id }).ConfigureAwait(false))
            .SingleAsync().ConfigureAwait(false))["h"].As<Neo4j.Driver.INode>();
        var stored = !node.Properties.ContainsKey("__oasisPurgePlaceholder");

        var lastVersion = await CountAsync(transaction, "MATCH (v:OasisRecordVersion {Kind:'Holon',RecordId:$id}) RETURN coalesce(max(v.Version),0) AS count", id).ConfigureAwait(false);
        var versions = stored ? 1 : 0;
        if (stored)
        {
            var snapshot = await ReadPurgeRecordAsync(transaction, node, token).ConfigureAwait(false);
            lastVersion = Math.Max(lastVersion, snapshot.Version);
            if (IsConcreteLocator(node))
            {
                var source = await CaptureConcreteReadOwnerAsync(transaction, _storageDriverEndpoint,
                    Array.Empty<CosmicConcreteTypeManifest>(), token.ThrowIfCancellationRequested, token).ConfigureAwait(false);
                var route = CosmicConcreteTypeRoute.ReadFrom(snapshot);
                if (route.IsError || route.Result == null) throw new InvalidDataException("The concrete payload has no valid route.");
                var capture = new CosmicConcreteTypeWriteCapture(source.Catalog,
                    new Dictionary<Guid, CosmicConcreteTypeRoute> { [snapshot.Id] = source.Catalog.Resolve(route.Result) });
                await new NeoConcreteMutation(transaction, source.Storage, capture)
                    .ApplyAsync(transaction, new[] { snapshot.Id }, hardDelete: true).ConfigureAwait(false);
            }
        }
        await RunPurgeAsync(transaction, "MATCH (h:Holon {Id:$id}) DETACH DELETE h", id).ConfigureAwait(false);
        versions += await CountAsync(transaction, "MATCH (v:OasisRecordVersion {Kind:'Holon',RecordId:$id}) DETACH DELETE v RETURN count(*) AS count", id).ConfigureAwait(false);
        var related = await CountAsync(transaction, "MATCH (r:CosmicReplicaHead {HolonId:$id}) DETACH DELETE r RETURN count(*) AS count", id).ConfigureAwait(false);
        await RunPurgeAsync(transaction, "MATCH (k:CosmicUniqueKey {HolonId:$id}) DETACH DELETE k", id).ConfigureAwait(false);

        var unreadable = 0;
        var receipts = await (await transaction.RunAsync("MATCH (r:CosmicWriteReceipt) WHERE r.ResultJson CONTAINS $id OR r.PreparationJson CONTAINS $id "
            + "RETURN r.OperationId AS operation, r.ResultJson AS result, r.PreparationJson AS preparation", new { id }).ConfigureAwait(false))
            .ToListAsync().ConfigureAwait(false);
        foreach (var receipt in receipts)
        {
            token.ThrowIfCancellationRequested();
            var carries = receipt["preparation"]?.As<string>() is { } preparation && preparation.Contains(id, StringComparison.OrdinalIgnoreCase);
            if (!carries && receipt["result"]?.As<string>() is { } json && !IsUnitOfWorkParentReceipt(json))
            {
                try { carries = HolonGraphWritePlan.Create(ConditionalHolonReceipt.Read(json), true, true, 0, 0).Nodes.Any(n => n.Snapshot.Id == holonId); }
                catch (Exception cause) when (cause is InvalidDataException or ArgumentException or InvalidCastException) { unreadable++; continue; }
            }
            if (!carries) continue;
            await (await transaction.RunAsync("MATCH (r:CosmicWriteReceipt {OperationId:$operation}) DETACH DELETE r",
                new { operation = receipt["operation"].As<string>() }).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
            related++;
        }

        var queued = await (await transaction.RunAsync("MATCH (o:CosmicHolonOutbox) WHERE o.PayloadJson CONTAINS $id "
            + "RETURN o.Sequence AS sequence, o.PayloadJson AS payload", new { id }).ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
        foreach (var item in queued)
        {
            token.ThrowIfCancellationRequested();
            var sequence = item["sequence"].As<long>();
            var payload = item["payload"].As<string>();
            string rewritten;
            try { rewritten = CommittedHolonReplicaPayload.WithoutHolon(payload, holonId); }
            catch (InvalidDataException) { unreadable++; continue; }
            if (rewritten == payload) continue;
            var query = rewritten == null ? "MATCH (o:CosmicHolonOutbox {Sequence:$sequence}) DETACH DELETE o"
                : "MATCH (o:CosmicHolonOutbox {Sequence:$sequence}) SET o.PayloadJson=$payload, o.PayloadDigest=$digest";
            await (await transaction.RunAsync(query, new
            {
                sequence, payload = rewritten ?? "",
                digest = rewritten == null ? "" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rewritten)))
            }).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
            related++;
        }

        await (await transaction.RunAsync("MERGE (p:CosmicPurgedHolon {HolonId:$id}) ON CREATE SET p.LastVersion=$version, p.PurgedAtUtc=$at "
            + "ON MATCH SET p.LastVersion=CASE WHEN $version > p.LastVersion THEN $version ELSE p.LastVersion END",
            new { id, version = (long)lastVersion, at = DateTime.UtcNow.ToString("O") }).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);

        return new HolonPurgeStoreOutcome
        {
            Store = "Neo4jOASIS", VersionsRemoved = versions,
            State = unreadable > 0 ? HolonPurgeStoreState.NotPurged
                : versions + related == 0 ? HolonPurgeStoreState.NothingToPurge : HolonPurgeStoreState.Purged,
            Message = unreadable > 0 ? unreadable + " queued payload(s) or receipt(s) could not be read and may still carry this holon; everything else was removed."
                : versions + related == 0 ? "No record found; the purge marker was recorded."
                : "All saved versions and queued copies were removed."
        };
    }

    private async Task<Holon> ReadPurgeRecordAsync(IAsyncTransaction transaction, Neo4j.Driver.INode node, CancellationToken token)
    {
        if (!IsConcreteLocator(node)) return ReadHolonNode(node);
        var source = await CaptureConcreteReadOwnerAsync(transaction, _storageDriverEndpoint,
            Array.Empty<CosmicConcreteTypeManifest>(), token.ThrowIfCancellationRequested, token).ConfigureAwait(false);
        return await ReadConcreteLocatorAsync(transaction, source, node, token).ConfigureAwait(false);
    }

    private static async Task<int> CountAsync(IAsyncTransaction transaction, string query, string id)
        => (await (await transaction.RunAsync(query, new { id }).ConfigureAwait(false)).SingleAsync().ConfigureAwait(false))["count"].As<int>();

    private static async Task RunPurgeAsync(IAsyncTransaction transaction, string query, string id)
        => await (await transaction.RunAsync(query, new { id }).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
}

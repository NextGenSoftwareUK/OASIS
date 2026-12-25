using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using INode = Neo4j.Driver.INode;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

/// <summary>The replica files of this source: whether each is in use and complete, and the run that fills one.</summary>
public sealed partial class NeoHolonReplicationOutbox : IHolonReplicationDestinationLifecycle
{
    private const int MaximumRefillDeliveries = 10000;

    public Task<OASISResult<IReadOnlyList<HolonReplicationDestinationBinding>>> ReadDestinationBindingsAsync(
        ProviderType targetAuthority, CancellationToken cancellationToken = default)
        => Execute(async tx => {
            var known = await NeoDestinationBindings.ReadAllAsync(tx, _expectedSource, targetAuthority).ConfigureAwait(false);
            return (new OASISResult<IReadOnlyList<HolonReplicationDestinationBinding>> { Result = known.Bindings }, false);
        }, () => {
            if (_expectedSource == null || targetAuthority == _expectedSource.Authority)
                throw new ArgumentException("A native-bound source and a different target are required.", nameof(targetAuthority));
        }, cancellationToken);

    private static async Task RunAsync(IAsyncTransaction tx, string query, object parameters)
        => await (await tx.RunAsync(query, parameters).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);

    private static async Task<INode> ApprovalAsync(IAsyncTransaction tx, string id)
    {
        var rows = await (await tx.RunAsync("MATCH (d:CosmicDestinationBinding {Key:$id}) RETURN d", new { id })
            .ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
        return rows.Count == 0 ? null : rows[0]["d"].As<INode>();
    }

    private static bool Flag(INode node, string name)
        => node.Properties.TryGetValue(name, out var value) && value is bool flag && flag;
    private static long Number(INode node, string name)
        => node.Properties.TryGetValue(name, out var value) && value is long number ? number : 0L;
    private static List<Guid> Ids(INode node, string name)
        => node.Properties.TryGetValue(name, out var value) && value is IEnumerable list
            ? list.Cast<object>().Select(id => Guid.Parse((string)id)).ToList() : new List<Guid>();

    public Task<OASISResult<HolonReplicaFileState>> RenewDestinationAsync(CosmicStorageIdentity target, TimeSpan retireAfter,
        CancellationToken cancellationToken = default)
        => Execute(async tx => {
            await NeoDestinationBindings.LockSequenceAsync(tx).ConfigureAwait(false);
            var id = NeoDestinationBindings.FileId(_expectedSource, target);
            var own = await ApprovalAsync(tx, id).ConfigureAwait(false);
            if (!HolonReplicationRoutes.IsPerHostStore(target.Authority))
                return (new OASISResult<HolonReplicaFileState>(own != null && Flag(own, "Filled")
                    ? HolonReplicaFileState.Filled : HolonReplicaFileState.Unfilled), false);
            var prefix = _expectedSource.BindingFingerprint + ":" + target.Authority + ":";
            var now = DateTime.UtcNow;
            if (own != null && !Flag(own, "Retired"))
                await RunAsync(tx, "MATCH (d:CosmicDestinationBinding {Key:$id}) SET d.LastSeenUtcTicks=$now",
                    new { id, now = now.Ticks }).ConfigureAwait(false);
            var retiring = await (await tx.RunAsync("MATCH (d:CosmicDestinationBinding) WHERE d.Key STARTS WITH $prefix "
                + "AND d.Key<>$id AND d.LastSeenUtcTicks<$before AND coalesce(d.Retired,false)=false "
                + "SET d.Retired=true, d.Filled=false REMOVE d.RefillId RETURN d",
                new { prefix, id, before = now.Subtract(retireAfter).Ticks }).ConfigureAwait(false))
                .ToListAsync().ConfigureAwait(false);
            // Nothing waiting for a retired file can ever be used. Only rows never started are removed.
            var closed = retiring.Select(row => row["d"].As<INode>())
                .Select(node => HolonDestinationBindingRecord.Read(Text(node, "RecordJson"), Text(node, "RecordDigest"),
                    _expectedSource, target.Authority).Route.TargetId).ToArray();
            if (closed.Length > 0)
                await RunAsync(tx, "MATCH (o:CosmicHolonOutbox) WHERE o.TargetId IN $closed AND o.DeliveryState='Pending' "
                    + "AND o.AttemptCount=0 DETACH DELETE o", new { closed }).ConfigureAwait(false);
            var state = own == null ? HolonReplicaFileState.Unfilled : Flag(own, "Retired") ? HolonReplicaFileState.Retired
                : Flag(own, "Filled") ? HolonReplicaFileState.Filled : HolonReplicaFileState.Unfilled;
            return (new OASISResult<HolonReplicaFileState>(state), true);
        }, () => {
            ArgumentNullException.ThrowIfNull(target);
            if (_expectedSource == null || target.Authority == _expectedSource.Authority)
                throw new ArgumentException("A native-bound source and a different target are required.", nameof(target));
            if (retireAfter < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(retireAfter));
        }, cancellationToken);

    private static async Task<bool> BeginFillingAsync(IAsyncTransaction tx, string id, string run, bool takeOver)
    {
        await NeoDestinationBindings.LockSequenceAsync(tx).ConfigureAwait(false);
        // A refill keeps the run it has. The registration check takes over a run a stopped process left.
        var begun = await (await tx.RunAsync("MATCH (d:CosmicDestinationBinding {Key:$id}) WHERE coalesce(d.Filled,false)=false "
            + "AND coalesce(d.Retired,false)=false AND ($takeOver OR d.RefillId IS NULL) "
            + "SET d.RefillId=$run, d.RefillAfter=$after, d.RefillCopyPhase=false, d.RefillFailed=0, "
            + "d.RefillCopyOnly=[], d.RefillNotVerified=[] RETURN count(d) AS count",
            new { id, run, takeOver, after = Guid.Empty.ToString("D") }).ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
        return begun["count"].As<long>() == 1;
    }

    private async Task<T> Unwrap<T>(Func<IAsyncTransaction, Task<(OASISResult<T> Result, bool Changed)>> action,
        CancellationToken cancellationToken)
    {
        var result = await Execute(action, () => { }, cancellationToken).ConfigureAwait(false);
        if (result.IsError) throw new InvalidOperationException(result.ErrorCode + " " + result.Message, result.Exception);
        return result.Result;
    }

    /// <summary>A newly registered file is complete only when this store is empty. The check is made after the file is
    /// committed as being filled, and counts only if no write cleared that run in the meantime.</summary>
    internal async Task FillIfEmptyAsync(string id, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var run = Guid.NewGuid().ToString("D");
            var began = await Unwrap<bool>(async tx => {
                var row = await ApprovalAsync(tx, id).ConfigureAwait(false);
                if (row == null || !Flag(row, "Unchecked")) return (new OASISResult<bool>(false), false);
                var started = await BeginFillingAsync(tx, id, run, true).ConfigureAwait(false);
                return (new OASISResult<bool>(started), started);
            }, cancellationToken).ConfigureAwait(false);
            if (!began) return;
            var done = await Unwrap<bool>(async tx => {
                await NeoDestinationBindings.LockSequenceAsync(tx).ConfigureAwait(false);
                var held = await (await tx.RunAsync("OPTIONAL MATCH (h:Holon) WITH h LIMIT 1 "
                    + "OPTIONAL MATCH (r:CosmicWriteReceipt) WITH h,r LIMIT 1 RETURN h IS NULL AND r IS NULL AS empty")
                    .ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
                var updated = await (await tx.RunAsync("MATCH (d:CosmicDestinationBinding {Key:$id}) WHERE d.RefillId=$run "
                    + "AND coalesce(d.Retired,false)=false SET d.Filled=$empty REMOVE d.RefillId, d.Unchecked "
                    + "RETURN count(d) AS count", new { id, run, empty = held["empty"].As<bool>() }).ConfigureAwait(false))
                    .SingleAsync().ConfigureAwait(false);
                var saved = updated["count"].As<long>() == 1;
                return (new OASISResult<bool>(saved), saved);
            }, cancellationToken).ConfigureAwait(false);
            if (done) return;
        }
    }

    internal Task<HolonReplicaRefillState> BeginOrResumeRefillAsync(CosmicStorageIdentity file, CancellationToken cancellationToken)
        => Unwrap<HolonReplicaRefillState>(async tx => {
            var id = NeoDestinationBindings.FileId(_expectedSource, file);
            var row = await ApprovalAsync(tx, id).ConfigureAwait(false);
            if (row == null || Flag(row, "Retired") || Flag(row, "Filled"))
                return (new OASISResult<HolonReplicaRefillState>(), false);
            if (!row.Properties.ContainsKey("RefillId"))
            {
                if (!await BeginFillingAsync(tx, id, Guid.NewGuid().ToString("D"), false).ConfigureAwait(false))
                    return (new OASISResult<HolonReplicaRefillState>(), false);
            }
            // Kept across restarted runs, so the time deliveries have waited adds up until the file is complete.
            await RunAsync(tx, "MATCH (d:CosmicDestinationBinding {Key:$id}) "
                + "SET d.RefillWaitingSinceUtcTicks=coalesce(d.RefillWaitingSinceUtcTicks,$now)",
                new { id, now = DateTime.UtcNow.Ticks }).ConfigureAwait(false);
            row = await ApprovalAsync(tx, id).ConfigureAwait(false);
            var state = new HolonReplicaRefillState(Guid.Parse(Text(row, "RefillId")), Flag(row, "RefillCopyPhase"),
                Guid.Parse(Text(row, "RefillAfter") ?? Guid.Empty.ToString("D")), (int)Number(row, "RefillFailed"),
                new DateTime(Number(row, "RefillNotBeforeUtcTicks"), DateTimeKind.Utc),
                Ids(row, "RefillCopyOnly"), Ids(row, "RefillNotVerified"));
            return (new OASISResult<HolonReplicaRefillState> { Result = state }, true);
        }, cancellationToken);

    internal Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeliveriesAsync(string targetId,
        Func<HolonReplicaRefillDelivery, bool> wanted, CancellationToken cancellationToken)
        => Unwrap<IReadOnlyList<HolonReplicaRefillDelivery>>(async tx => {
            var rows = await (await tx.RunAsync("MATCH (o:CosmicHolonOutbox {TargetId:$target}) "
                + "WHERE o.DeliveryState<>'Completed' RETURN o ORDER BY o.Sequence LIMIT $limit",
                new { target = targetId, limit = (long)MaximumRefillDeliveries + 1 }).ConfigureAwait(false))
                .ToListAsync().ConfigureAwait(false);
            if (rows.Count > MaximumRefillDeliveries)
                throw new InvalidOperationException("Too many unfinished deliveries to refill safely; the copy stays incomplete.");
            var found = rows.Select(record =>
            {
                var row = record["o"].As<INode>();
                var value = ValidateRow(row);
                ValidatePayload(row, value.Operation);
                var delivery = CommittedHolonReplicaPayload.ReadForTarget(Text(row, "PayloadJson"), targetId);
                var records = HolonGraphWritePlan.Create(delivery.Roots, delivery.SaveChildren, delivery.Recursive,
                        delivery.MaxChildDepth, 0).Nodes
                    .Select(node => new HolonReplicaRefillRecord(node.Snapshot.Id, node.Snapshot.Version, node.Snapshot.VersionId))
                    .ToList();
                return new HolonReplicaRefillDelivery(Long(row, "Sequence").ToString(System.Globalization.CultureInfo.InvariantCulture),
                    value.State == HolonDeliveryState.Pending && value.Attempts == 0,
                    delivery.Operation != ConditionalHolonOperation.Save, records);
            }).Where(wanted).ToList();
            return (new OASISResult<IReadOnlyList<HolonReplicaRefillDelivery>> { Result = found }, false);
        }, cancellationToken);

    internal Task<HolonReplicaRefillWait> ReadRefillWaitAsync(CosmicStorageIdentity file, string targetId, int maximum,
        CancellationToken cancellationToken)
        => Unwrap<HolonReplicaRefillWait>(async tx => {
            var row = await ApprovalAsync(tx, NeoDestinationBindings.FileId(_expectedSource, file)).ConfigureAwait(false);
            var waiting = await (await tx.RunAsync("MATCH (o:CosmicHolonOutbox {TargetId:$target}) "
                + "WHERE o.DeliveryState<>'Completed' WITH o LIMIT $limit RETURN count(o) AS count",
                new { target = targetId, limit = (long)maximum }).ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
            var since = row != null && row.Properties.ContainsKey("RefillWaitingSinceUtcTicks")
                ? new DateTime(Number(row, "RefillWaitingSinceUtcTicks"), DateTimeKind.Utc) : (DateTime?)null;
            return (new OASISResult<HolonReplicaRefillWait>
                { Result = new HolonReplicaRefillWait(since, (int)waiting["count"].As<long>()) }, false);
        }, cancellationToken);

    internal Task<bool> SaveRefillAsync(CosmicStorageIdentity file, HolonReplicaRefillState state,
        IReadOnlyCollection<string> coveredRowIds, bool filled, CancellationToken cancellationToken)
        => Unwrap<bool>(async tx => {
            await NeoDestinationBindings.LockSequenceAsync(tx).ConfigureAwait(false);
            var run = state.RunId.ToString("D");
            var saved = await (await tx.RunAsync("MATCH (d:CosmicDestinationBinding {Key:$id}) WHERE d.RefillId=$run "
                + "AND coalesce(d.Retired,false)=false SET d.RefillAfter=$after, d.RefillCopyPhase=$phase, d.RefillFailed=$failed, "
                + "d.RefillNotBeforeUtcTicks=$notBefore, d.RefillCopyOnly=$copyOnly, d.RefillNotVerified=$notVerified, "
                + "d.Filled=$filled "
                + "FOREACH (ignored IN CASE WHEN $filled THEN [1] ELSE [] END | "
                + "REMOVE d.RefillId, d.Unchecked, d.RefillWaitingSinceUtcTicks) RETURN count(d) AS count",
                new { id = NeoDestinationBindings.FileId(_expectedSource, file), run, after = state.After.ToString("D"),
                    phase = state.CopyOnlyPhase, failed = (long)state.Failed, notBefore = state.NotBeforeUtc.Ticks,
                    copyOnly = state.CopyOnly.Select(value => value.ToString("D")).ToArray(),
                    notVerified = state.NotVerified.Select(value => value.ToString("D")).ToArray(), filled })
                .ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
            if (saved["count"].As<long>() != 1) return (new OASISResult<bool> { Result = false }, false);
            if (coveredRowIds.Count > 0)
                // Only deliveries never attempted; payload and history are kept.
                await RunAsync(tx, "MATCH (o:CosmicHolonOutbox) WHERE o.Sequence IN $sequences AND o.DeliveryState='Pending' "
                    + "AND o.AttemptCount=0 SET o.DeliveryState='Completed', o.CompletedAtUtcTicks=$now, o.CoveredByRefill=$run",
                    new { sequences = coveredRowIds.Select(id => long.Parse(id, System.Globalization.CultureInfo.InvariantCulture))
                        .ToArray(), now = DateTime.UtcNow.Ticks, run }).ConfigureAwait(false);
            return (new OASISResult<bool> { Result = true }, true);
        }, cancellationToken);

    internal Task<IReadOnlyList<Guid>> ReadUnservedRecordsAsync(CosmicStorageIdentity file, CancellationToken cancellationToken)
        => Unwrap<IReadOnlyList<Guid>>(async tx => {
            var row = await ApprovalAsync(tx, NeoDestinationBindings.FileId(_expectedSource, file)).ConfigureAwait(false);
            IReadOnlyList<Guid> ids = row == null ? new List<Guid>()
                : Ids(row, "RefillCopyOnly").Union(Ids(row, "RefillNotVerified")).ToList();
            return (new OASISResult<IReadOnlyList<Guid>> { Result = ids }, false);
        }, cancellationToken);
}

#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    public interface IHolonReplicaRecordListing
    {
        /// <summary>One page of record ids in the store's id order, after the cursor.</summary>
        Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after, int take, CancellationToken cancellationToken = default);
    }

    /// <summary>Progress of one filling run, kept with the source's approval of the replica file.</summary>
    public sealed record HolonReplicaRefillState(Guid RunId, bool CopyOnlyPhase, Guid After, int Failed, DateTime NotBeforeUtc,
        IReadOnlyList<Guid> CopyOnly);

    public sealed record HolonReplicaRefillRecord(Guid Id, int Version, Guid VersionId);

    /// <summary>An unfinished delivery to the file. Fresh means never attempted.</summary>
    public sealed record HolonReplicaRefillDelivery(string RowId, bool Fresh, bool IsDelete,
        IReadOnlyList<HolonReplicaRefillRecord> Records);

    public interface IHolonReplicaRefillSource : IHolonReplicaRecordListing
    {
        /// <summary>The current run for a file that is not complete, starting one if there is none. Null when the file is
        /// complete, retired or not registered.</summary>
        Task<HolonReplicaRefillState> BeginOrResumeRefillAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
            CancellationToken cancellationToken = default);
        Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeliveriesAsync(string targetId,
            CancellationToken cancellationToken = default);
        /// <summary>In one transaction, only while the file is still in this run: saves progress, completes the covered
        /// deliveries and, when asked, marks the file complete. False means a write cleared the run.</summary>
        Task<bool> SaveRefillAsync(CosmicStorageIdentity source, CosmicStorageIdentity file, HolonReplicaRefillState state,
            IReadOnlyCollection<string> coveredRowIds, bool filled, CancellationToken cancellationToken = default);
        /// <summary>Records found only on the file when it was filled.</summary>
        Task<IReadOnlyList<Guid>> ReadCopyOnlyRecordsAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Fills a replica file from the main store while the service runs. The caller delivers nothing to the file until it
    /// is complete, so changes made meanwhile wait in the main store's queue. A file is marked complete only after every
    /// record of the main store was found on it at the same revision or is named by a waiting delivery, and no write that
    /// queues nothing was made since the run started. Anything else leaves it incomplete.
    /// </summary>
    public static class HolonReplicaRefill
    {
        private const int MaximumListed = 10000;
        public const int MaximumCopyOnly = 1000;
        private static readonly Guid RefillActor = new("5d1f0b7e-52a4-4c57-9a57-3f6f4f1f6a21");

        public static async Task RunBatchAsync(IHolonReplicaRefillSource refill, IOASISStorageProvider main,
            IOASISStorageProvider copy, HolonReplicationRouteBinding route, int recordsPerSecond, TimeSpan retryAfter,
            Action<string> report, CancellationToken cancellationToken = default)
        {
            if (recordsPerSecond < 1 || recordsPerSecond > 50)
                throw new ArgumentOutOfRangeException(nameof(recordsPerSecond), "A rate of 1 to 50 records a second is required.");
            var state = await refill.BeginOrResumeRefillAsync(route.SourceStorage, route.TargetStorage, cancellationToken)
                .ConfigureAwait(false);
            if (state == null || state.NotBeforeUtc > DateTime.UtcNow) return;
            if (copy is not IBoundCommittedHolonReplicaInitializationRecoveryStorageProvider receiver
                || copy is not IHolonReplicaRecordListing copyListing)
                throw new InvalidOperationException("This store cannot be refilled; it stays incomplete.");

            var pause = TimeSpan.FromSeconds(1d / recordsPerSecond);
            var batch = Math.Min(500, recordsPerSecond * 10);
            var rows = await refill.ReadRefillDeliveriesAsync(route.TargetId, cancellationToken).ConfigureAwait(false);
            // Records with a held or attempted delivery, or with changes the copy has not passed back, are not touched.
            var skip = (await ReadCopyUnfinishedAsync(copy, route, cancellationToken).ConfigureAwait(false)).ToHashSet();
            skip.UnionWith(rows.Where(row => !row.Fresh).SelectMany(row => row.Records).Select(record => record.Id));

            var loaded = new Dictionary<Guid, (bool Failed, IHolon Main, IHolon Copy)>();
            async Task<bool> Covered(HolonReplicaRefillDelivery row)
            {
                foreach (var record in row.Records)
                {
                    if (!loaded.TryGetValue(record.Id, out var both))
                    {
                        await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
                        var source = await ReplicaBackfill.LoadAsync(main, record.Id).ConfigureAwait(false);
                        var replica = await ReplicaBackfill.LoadAsync(copy, record.Id).ConfigureAwait(false);
                        loaded[record.Id] = both = (source.Failed || replica.Failed, source.Record, replica.Record);
                    }
                    if (both.Failed) return false;
                    var gone = both.Main == null || both.Main.IsDeleted;
                    if (both.Copy == null) { if (!gone) return false; }
                    else if (gone || both.Copy.VersionId != both.Main.VersionId
                        || record.Version >= both.Copy.Version && record.VersionId != both.Copy.VersionId) return false;
                }
                return true;
            }
            async Task<List<string>> CoveredRows(Func<HolonReplicaRefillDelivery, bool> consider,
                IReadOnlyList<HolonReplicaRefillDelivery> current)
            {
                var covered = new List<string>();
                foreach (var row in current.Where(row => row.Fresh && consider(row) && !row.Records.Any(r => skip.Contains(r.Id))))
                    if (await Covered(row).ConfigureAwait(false)) covered.Add(row.RowId);
                return covered;
            }

            if (!state.CopyOnlyPhase)
            {
                var run = await ReplicaBackfill.RunAsync(new ReplicaBackfillOptions(RefillActor, route.SourceId,
                        route.SourceStorage.Authority, route.TargetStorage.Authority, true, batch, pause, state.After,
                        RequireConfirmation: false), refill.ReadHolonIdsAfterAsync, main, copy,
                    (request, token) => receiver.InitializeBoundCommittedHolonReplicaAsync(request, route.TargetStorage, token),
                    skip, cancellationToken).ConfigureAwait(false);
                // Read after the records, so every delivery up to the copied revisions is listed.
                rows = await refill.ReadRefillDeliveriesAsync(route.TargetId, cancellationToken).ConfigureAwait(false);
                var verified = run.VerifiedIds.ToHashSet();
                var done = await CoveredRows(row => row.Records.Any(r => verified.Contains(r.Id)), rows).ConfigureAwait(false);
                // A difference with a delivery still waiting is that delivery's to settle; it is listed until it is.
                var waiting = rows.SelectMany(row => row.Records).Select(record => record.Id).ToHashSet();
                var differs = run.DifferentIds.Where(id => !waiting.Contains(id)).ToList();
                foreach (var failure in run.Failed.Take(20)) report($"Record {failure.Id} was not copied: {failure.Code}.");
                foreach (var id in differs.Take(20)) report($"Record {id} differs on the copy and was not overwritten.");
                await refill.SaveRefillAsync(route.SourceStorage, route.TargetStorage, state with
                    {
                        CopyOnlyPhase = run.Finished, After = run.Finished ? Guid.Empty : run.LastId,
                        Failed = state.Failed + run.Failed.Count + differs.Count
                    }, done, false, cancellationToken).ConfigureAwait(false);
                return;
            }

            var ids = await copyListing.ReadHolonIdsAfterAsync(state.After, batch, cancellationToken).ConfigureAwait(false);
            var failed = state.Failed;
            var copyOnly = state.CopyOnly.ToHashSet();
            foreach (var id in ids.Where(id => !skip.Contains(id)))
            {
                await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
                var source = await ReplicaBackfill.LoadAsync(main, id).ConfigureAwait(false);
                if (source.Failed) { failed++; continue; }
                if (source.Record != null) continue;
                var replica = await ReplicaBackfill.LoadAsync(copy, id).ConfigureAwait(false);
                if (replica.Failed) failed++;
                else if (replica.Record != null && !replica.Record.IsDeleted && copyOnly.Add(id))
                    report($"Record {id} is only on the copy.");
            }
            if (copyOnly.Count > MaximumCopyOnly)
            {
                report("Too many records are only on the copy to list; it stays incomplete.");
                copyOnly = copyOnly.Take(MaximumCopyOnly).ToHashSet();
                failed++;
            }
            if (ids.Count == batch)
            {
                await refill.SaveRefillAsync(route.SourceStorage, route.TargetStorage,
                    state with { After = ids[ids.Count - 1], Failed = failed, CopyOnly = copyOnly.ToList() },
                    Array.Empty<string>(), false, cancellationToken).ConfigureAwait(false);
                return;
            }
            rows = await refill.ReadRefillDeliveriesAsync(route.TargetId, cancellationToken).ConfigureAwait(false);
            var deletes = rows.Where(row => row.IsDelete).SelectMany(row => row.Records).Select(record => record.Id).ToHashSet();
            var settled = await CoveredRows(row => row.Records.All(r => deletes.Contains(r.Id)), rows).ConfigureAwait(false);
            var complete = failed == 0;
            var next = complete ? state with { Failed = 0, CopyOnly = copyOnly.ToList() }
                : state with { CopyOnlyPhase = false, After = Guid.Empty, Failed = 0, CopyOnly = Array.Empty<Guid>(),
                    NotBeforeUtc = DateTime.UtcNow.Add(retryAfter) };
            if (!complete)
                report($"The copy stays incomplete: {failed} records could not be verified. It is tried again after {next.NotBeforeUtc:u}.");
            if (await refill.SaveRefillAsync(route.SourceStorage, route.TargetStorage, next, settled, complete, cancellationToken)
                    .ConfigureAwait(false) && complete)
                report("The copy is complete.");
        }

        /// <summary>The separate, confirmed step for records that exist only on a copy. A dry run lists them; applying
        /// copies only confirmed ids to the main store and never replaces anything there.</summary>
        public static async Task<ReplicaBackfillReport> CopyBackAsync(IOASISStorageProvider copy, IOASISStorageProvider main,
            Guid operatorId, bool apply, int limit, int recordsPerSecond, Guid after, IReadOnlyCollection<Guid> confirmedIds,
            CancellationToken cancellationToken = default)
        {
            if (recordsPerSecond < 1 || recordsPerSecond > 50)
                throw new ArgumentOutOfRangeException(nameof(recordsPerSecond), "A rate of 1 to 50 records a second is required.");
            if (copy is not IHolonReplicaRecordListing listing
                || main is not IBoundCommittedHolonReplicaInitializationRecoveryStorageProvider receiver)
                throw new ArgumentException("These stores do not support a copy back.");
            var route = new HolonReplicationRouteBinding(
                await HolonReplicationRouteBinding.CapturePinnedAsync(copy, cancellationToken).ConfigureAwait(false),
                await HolonReplicationRouteBinding.CapturePinnedAsync(main, cancellationToken).ConfigureAwait(false),
                "refill-copy-back");
            var waiting = await ReadUnfinishedAsync(copy, route.SourceStorage, route.TargetStorage, cancellationToken)
                .ConfigureAwait(false);
            return await ReplicaBackfill.RunAsync(new ReplicaBackfillOptions(operatorId, route.SourceId,
                    route.SourceStorage.Authority, route.TargetStorage.Authority, apply, limit,
                    TimeSpan.FromSeconds(1d / recordsPerSecond), after, confirmedIds), listing.ReadHolonIdsAfterAsync, copy, main,
                (request, token) => receiver.InitializeBoundCommittedHolonReplicaAsync(request, route.TargetStorage, token),
                waiting.ToHashSet(), cancellationToken).ConfigureAwait(false);
        }

        private static Task<IReadOnlyList<Guid>> ReadCopyUnfinishedAsync(IOASISStorageProvider copy,
            HolonReplicationRouteBinding route, CancellationToken cancellationToken)
            => ReadUnfinishedAsync(copy, route.TargetStorage, route.SourceStorage, cancellationToken);

        private static async Task<IReadOnlyList<Guid>> ReadUnfinishedAsync(IOASISStorageProvider from,
            CosmicStorageIdentity fromStorage, CosmicStorageIdentity toStorage, CancellationToken cancellationToken)
        {
            var outbox = (from as IBoundHolonReplicationOutboxSource)?.GetBoundHolonReplicationOutbox(fromStorage);
            if (outbox == null || outbox.IsError || outbox.Result is not IHolonReplicationUnfinishedRecords queue)
                throw new InvalidOperationException("The copy's own queue cannot be read.");
            var unfinished = await queue.ReadUnfinishedRecordsAsync(toStorage, MaximumListed, cancellationToken)
                .ConfigureAwait(false);
            if (unfinished.IsError || unfinished.Result == null || !unfinished.Result.IsComplete)
                throw new InvalidOperationException("The copy's own queue cannot be listed in full: " + unfinished.Message);
            return unfinished.Result.Records;
        }
    }
}

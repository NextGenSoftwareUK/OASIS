#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    public interface IHolonReplicaRecordListing
    {
        /// <summary>One page of record ids in the store's id order, after the cursor.</summary>
        Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after, int take, CancellationToken cancellationToken = default);
    }

    /// <summary>A replica's own connection for one refill batch, so its loads and writes never share the context that
    /// requests use. Not for concurrent calls.</summary>
    public interface IHolonReplicaRefillSession : IDisposable
    {
        /// <summary>The record alone, without its children.</summary>
        Task<OASISResult<IHolon>> LoadHolonAsync(Guid id);
        /// <summary>A first copy of a record the replica lacks.</summary>
        Task<OASISResult<IEnumerable<IHolon>>> InitializeAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default);
        /// <summary>Replaces an older record with the main store's current one. Writes only while the record is still at
        /// <paramref name="replacesVersionId"/> and the replica has no unfinished change of its own for it.</summary>
        Task<OASISResult<IEnumerable<IHolon>>> RefreshAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage, Guid replacesVersionId, CancellationToken cancellationToken = default);
    }

    public interface IHolonReplicaRefillTarget
    {
        IHolonReplicaRefillSession OpenRefillSession();
    }

    /// <summary>Progress of one filling run, kept with the source's approval of the replica file.</summary>
    public sealed record HolonReplicaRefillState(Guid RunId, bool CopyOnlyPhase, Guid After, int Failed, DateTime NotBeforeUtc,
        IReadOnlyList<Guid> CopyOnly, IReadOnlyList<Guid> NotVerified);

    /// <summary>How long deliveries have waited for a file that is not complete, and how many are waiting.</summary>
    public sealed record HolonReplicaRefillWait(DateTime? SinceUtc, long Waiting);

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
        /// <summary>The unfinished deliveries to the file that name any of these records.</summary>
        Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeliveriesAsync(string targetId,
            IReadOnlyCollection<Guid> records, CancellationToken cancellationToken = default);
        /// <summary>The unfinished deletes waiting for the file.</summary>
        Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeletesAsync(string targetId,
            CancellationToken cancellationToken = default);
        /// <summary>Counts no further than <paramref name="maximum"/>.</summary>
        Task<HolonReplicaRefillWait> ReadRefillWaitAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
            string targetId, int maximum, CancellationToken cancellationToken = default);
        /// <summary>In one transaction, only while the file is still in this run: saves progress, completes the covered
        /// deliveries and, when asked, marks the file complete. False means a write cleared the run.</summary>
        Task<bool> SaveRefillAsync(CosmicStorageIdentity source, CosmicStorageIdentity file, HolonReplicaRefillState state,
            IReadOnlyCollection<string> coveredRowIds, bool filled, CancellationToken cancellationToken = default);
        /// <summary>Records the file must not serve: found only on it, or not verified when it was filled.</summary>
        Task<IReadOnlyList<Guid>> ReadUnservedRecordsAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Fills a replica file from the main store while the service runs. The caller delivers nothing to the file until it
    /// is complete, so changes made meanwhile wait in the main store's queue, up to the caller's limit. A file is marked
    /// complete only after every record of the main store was read, and no write that queues nothing was made since the run
    /// started. A record that differs or was skipped, and has no waiting delivery of its current version, is listed as not
    /// verified and is not served from the file. An unreadable record, or too long a list, leaves the file incomplete.
    /// </summary>
    public static class HolonReplicaRefill
    {
        private const int MaximumListed = 10000;
        public const int MaximumCopyOnly = 1000;
        public const int MaximumNotVerified = 1000;

        /// <summary>A server store whose completeness a source tracks, so that it can be filled, marked caught up and
        /// served in an outage. There is one of it for all hosts.</summary>
        public static bool IsTrackedServerStore(ProviderType type) => type == ProviderType.Neo4jOASIS;

        /// <summary>A replica store whose completeness a source tracks: every per-host file, and a tracked server store.</summary>
        public static bool IsTracked(ProviderType type)
            => HolonReplicationRoutes.IsPerHostStore(type) || IsTrackedServerStore(type);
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
            if (copy is not IHolonReplicaRefillTarget target || copy is not IHolonReplicaRecordListing copyListing)
                throw new InvalidOperationException("This store cannot be refilled; it stays incomplete.");
            using var session = target.OpenRefillSession();

            var pause = TimeSpan.FromSeconds(1d / recordsPerSecond);
            var batch = Math.Min(500, recordsPerSecond * 10);
            // Records with a held or attempted delivery, or with changes the copy has not passed back, are not touched.
            var skip = (await ReadCopyUnfinishedAsync(copy, route, cancellationToken).ConfigureAwait(false)).ToHashSet();

            // The deliveries naming these records, and those naming any record they share a delivery with.
            async Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadAround(IReadOnlyCollection<Guid> records)
            {
                if (records.Count == 0) return Array.Empty<HolonReplicaRefillDelivery>();
                var found = await refill.ReadRefillDeliveriesAsync(route.TargetId, records, cancellationToken).ConfigureAwait(false);
                var all = found.SelectMany(row => row.Records).Select(record => record.Id).Union(records).ToList();
                if (all.Count > records.Count)
                    found = await refill.ReadRefillDeliveriesAsync(route.TargetId, all, cancellationToken).ConfigureAwait(false);
                skip.UnionWith(found.Where(row => !row.Fresh).SelectMany(row => row.Records).Select(record => record.Id));
                return found;
            }

            var loaded = new Dictionary<Guid, (bool Failed, IHolon Main, IHolon Copy)>();
            async Task<(bool Failed, IHolon Main, IHolon Copy)> Both(Guid id)
            {
                if (loaded.TryGetValue(id, out var both)) return both;
                await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
                var source = await ReplicaBackfill.LoadAsync(main, id).ConfigureAwait(false);
                var replica = await ReplicaBackfill.LoadAsync(session.LoadHolonAsync, id).ConfigureAwait(false);
                return loaded[id] = (source.Failed || replica.Failed, source.Record, replica.Record);
            }
            async Task<bool> Covered(HolonReplicaRefillDelivery row)
            {
                foreach (var record in row.Records)
                {
                    var both = await Both(record.Id).ConfigureAwait(false);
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
            // True only when a delivery that can still be made brings the record to the main store's current state.
            async Task<bool> WaitingSettles(Guid id, IReadOnlyList<HolonReplicaRefillDelivery> current)
            {
                if (skip.Contains(id)) return false;
                var waiting = current.Where(row => row.Records.Any(r => r.Id == id)).ToList();
                if (waiting.Count == 0) return false;
                var both = await Both(id).ConfigureAwait(false);
                if (both.Failed) return false;
                if (both.Main == null || both.Main.IsDeleted) return waiting.Any(row => row.IsDelete);
                return waiting.Any(row => row.Records.Any(r => r.Id == id && r.VersionId == both.Main.VersionId));
            }
            var notVerified = state.NotVerified.ToHashSet();
            // Returns one failure when the list is too long to keep, which leaves the file incomplete.
            int LimitNotVerified()
            {
                if (notVerified.Count <= MaximumNotVerified) return 0;
                report("Too many records on the copy are not verified to list; it stays incomplete.");
                notVerified = notVerified.Take(MaximumNotVerified).ToHashSet();
                return 1;
            }

            if (!state.CopyOnlyPhase)
            {
                var page = await refill.ReadHolonIdsAfterAsync(state.After, batch, cancellationToken).ConfigureAwait(false);
                await ReadAround(page).ConfigureAwait(false);
                var run = await ReplicaBackfill.RunAsync(new ReplicaBackfillOptions(RefillActor, route.SourceId,
                        route.SourceStorage.Authority, route.TargetStorage.Authority, true, batch, pause, state.After,
                        RequireConfirmation: false), (_, _, _) => Task.FromResult(page), main, copy,
                    (request, token) => session.InitializeAsync(request, route.TargetStorage, token),
                    skip, cancellationToken, session.LoadHolonAsync).ConfigureAwait(false);
                // Read after the records, so every delivery up to the copied revisions is listed.
                var rows = await ReadAround(page).ConfigureAwait(false);
                var verified = run.VerifiedIds.ToHashSet();
                var differs = new List<Guid>();
                var refreshed = false;
                foreach (var id in run.DifferentIds)
                {
                    // An older record nothing is waiting to change is brought up to date in place.
                    if (!skip.Contains(id) && !rows.Any(row => row.Records.Any(r => r.Id == id)))
                    {
                        var both = await Both(id).ConfigureAwait(false);
                        if (await RefreshAsync(session, route, both, report, cancellationToken).ConfigureAwait(false))
                        {
                            // The copy now holds exactly this revision, so only a delivery up to it is covered by it.
                            loaded[id] = (false, both.Main, both.Main);
                            verified.Add(id);
                            refreshed = true;
                            continue;
                        }
                    }
                    differs.Add(id);
                }
                // A change queued while records were being refreshed may be in what was just written: list it, so it is
                // closed rather than delivered to a copy that already has it.
                if (refreshed) rows = await ReadAround(page).ConfigureAwait(false);
                foreach (var id in differs.Concat(run.SkippedIds))
                    if (!await WaitingSettles(id, rows).ConfigureAwait(false) && notVerified.Add(id))
                        report($"Record {id} is not verified on the copy and is not served from it.");
                var done = await CoveredRows(row => row.Records.Any(r => verified.Contains(r.Id)), rows).ConfigureAwait(false);
                foreach (var failure in run.Failed.Take(20)) report($"Record {failure.Id} was not copied: {failure.Code}.");
                var tooMany = LimitNotVerified();
                await refill.SaveRefillAsync(route.SourceStorage, route.TargetStorage, state with
                    {
                        CopyOnlyPhase = run.Finished, After = run.Finished ? Guid.Empty : run.LastId,
                        Failed = state.Failed + run.Failed.Count + tooMany, NotVerified = notVerified.ToList()
                    }, done, false, cancellationToken).ConfigureAwait(false);
                return;
            }

            var ids = await copyListing.ReadHolonIdsAfterAsync(state.After, batch, cancellationToken).ConfigureAwait(false);
            var queued = await ReadAround(ids).ConfigureAwait(false);
            var failed = state.Failed;
            var copyOnly = state.CopyOnly.ToHashSet();
            foreach (var id in ids)
            {
                if (skip.Contains(id))
                {
                    notVerified.Add(id);
                    continue;
                }
                await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
                var source = await ReplicaBackfill.LoadAsync(main, id).ConfigureAwait(false);
                if (source.Failed) { failed++; continue; }
                if (source.Record != null) continue;
                var replica = await ReplicaBackfill.LoadAsync(session.LoadHolonAsync, id).ConfigureAwait(false);
                if (replica.Failed) failed++;
                else if (replica.Record != null && !replica.Record.IsDeleted
                    // A record deleted during the fill, with its delete still to come, is not one the main store never had.
                    && !queued.Any(row => row.IsDelete && row.Records.Any(r => r.Id == id)) && copyOnly.Add(id))
                    report($"Record {id} is only on the copy.");
            }
            if (copyOnly.Count > MaximumCopyOnly)
            {
                report("Too many records are only on the copy to list; it stays incomplete.");
                copyOnly = copyOnly.Take(MaximumCopyOnly).ToHashSet();
                failed++;
            }
            failed += LimitNotVerified();
            if (ids.Count == batch)
            {
                await refill.SaveRefillAsync(route.SourceStorage, route.TargetStorage,
                    state with { After = ids[ids.Count - 1], Failed = failed, CopyOnly = copyOnly.ToList(),
                        NotVerified = notVerified.ToList() },
                    Array.Empty<string>(), false, cancellationToken).ConfigureAwait(false);
                return;
            }
            var deletes = (await refill.ReadRefillDeletesAsync(route.TargetId, cancellationToken).ConfigureAwait(false))
                .SelectMany(row => row.Records).Select(record => record.Id).ToHashSet();
            var settled = await CoveredRows(row => row.Records.All(r => deletes.Contains(r.Id)),
                await ReadAround(deletes).ConfigureAwait(false)).ConfigureAwait(false);
            var complete = failed == 0;
            var next = complete ? state with { Failed = 0, CopyOnly = copyOnly.ToList(), NotVerified = notVerified.ToList() }
                : state with { CopyOnlyPhase = false, After = Guid.Empty, Failed = 0, CopyOnly = Array.Empty<Guid>(),
                    NotVerified = Array.Empty<Guid>(), NotBeforeUtc = DateTime.UtcNow.Add(retryAfter) };
            if (!complete)
                report($"The copy stays incomplete: {failed} records could not be verified. It is tried again after {next.NotBeforeUtc:u}.");
            if (await refill.SaveRefillAsync(route.SourceStorage, route.TargetStorage, next, settled, complete, cancellationToken)
                    .ConfigureAwait(false) && complete)
                report("The copy is complete.");
        }

        /// <summary>Only a live record the copy holds at a lower version is replaced; a copy that is ahead is left as it is.</summary>
        private static async Task<bool> RefreshAsync(IHolonReplicaRefillSession copy, HolonReplicationRouteBinding route,
            (bool Failed, IHolon Main, IHolon Copy) both, Action<string> report, CancellationToken cancellationToken)
        {
            var (failed, current, held) = both;
            if (failed || current == null || current.IsDeleted || held == null || held.Version >= current.Version) return false;
            var operation = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"replica-refresh|{route.TargetStorage.Authority}|{current.Id:N}|{held.VersionId:N}|{current.VersionId:N}"))
                .Take(16).ToArray());
            try
            {
                var applied = await copy.RefreshAsync(new CommittedHolonReplicaRequest(operation, route.SourceId,
                        route.SourceStorage.Authority, RefillActor, ConditionalHolonOperation.Save, new[] { current },
                        saveChildren: false), route.TargetStorage, held.VersionId, cancellationToken).ConfigureAwait(false);
                if (applied != null && !applied.IsError) return true;
                report($"Record {current.Id} was not brought up to date: {applied?.ErrorCode ?? "NO_RESULT"}.");
            }
            catch (Exception cause) when (cause is ArgumentException or System.IO.InvalidDataException)
            {
                report($"Record {current.Id} was not brought up to date: SOURCE_NOT_REPLICABLE.");
            }
            return false;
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

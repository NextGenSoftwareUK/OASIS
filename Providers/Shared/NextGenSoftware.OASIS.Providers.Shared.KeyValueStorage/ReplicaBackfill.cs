#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>With RequireConfirmation, only ids in ConfirmedIds are copied; a refill copies every missing record.</summary>
    public sealed record ReplicaBackfillOptions(Guid OperatorId, string SourceId, ProviderType SourceAuthority,
        ProviderType TargetAuthority, bool Apply, int Limit, TimeSpan Pause, Guid After,
        IReadOnlyCollection<Guid> ConfirmedIds = null, bool RequireConfirmation = true);

    public sealed record ReplicaBackfillFailure(Guid Id, string Code);

    /// <summary>LastId is the cursor for the next run; Finished says there is nothing after it. VerifiedIds hold the
    /// source's revision on the target. DifferentIds are on both sides at different revisions and were not touched.</summary>
    public sealed record ReplicaBackfillReport(int Examined, int Copied, int Deleted, IReadOnlyList<Guid> MissingIds,
        IReadOnlyList<Guid> VerifiedIds, IReadOnlyList<Guid> DifferentIds, IReadOnlyList<Guid> SkippedIds,
        IReadOnlyList<ReplicaBackfillFailure> Failed, IReadOnlyList<Guid> UnknownConfirmedIds, Guid LastId, bool Finished)
    {
        public string Warning => MissingIds.Count == 0 ? null
            : "The target does not have the records in MissingIds. It cannot tell a record it never had from one deleted "
              + "there, so any of them may have been deleted on the target.";
    }

    /// <summary>
    /// Copies records one store has and another lacks, each as a first copy, through the target's own initialization
    /// checks. It never replaces or removes anything on the target. A run is bounded by Limit, paced by Pause and resumed
    /// from LastId. The refill of a replica and the confirmed copy back to the main store both use it.
    /// </summary>
    public static class ReplicaBackfill
    {
        public const int MaxLimit = 1000;

        public static async Task<ReplicaBackfillReport> RunAsync(ReplicaBackfillOptions options,
            Func<Guid, int, CancellationToken, Task<IReadOnlyList<Guid>>> listIds, IOASISStorageProvider source,
            IOASISStorageProvider target,
            Func<CommittedHolonReplicaRequest, CancellationToken, Task<OASISResult<IEnumerable<IHolon>>>> initialize,
            IReadOnlyCollection<Guid> skip = null, CancellationToken cancellationToken = default,
            Func<Guid, Task<OASISResult<IHolon>>> loadTarget = null)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(listIds);
            ArgumentNullException.ThrowIfNull(initialize);
            if (options.OperatorId == Guid.Empty || options.Limit < 1 || options.Limit > MaxLimit)
                throw new ArgumentException("A backfill needs an operator and a limit of 1 to 1000.");
            if (options.Apply && options.RequireConfirmation && (options.ConfirmedIds == null || options.ConfirmedIds.Count == 0))
                throw new ArgumentException("Copying needs the ids confirmed from a dry run.");

            var ids = await listIds(options.After, options.Limit, cancellationToken).ConfigureAwait(false);
            int copied = 0, deleted = 0;
            var failed = new List<ReplicaBackfillFailure>();
            var missing = new List<Guid>();
            var verified = new List<Guid>();
            var different = new List<Guid>();
            var skipped = new List<Guid>();
            var last = options.After;
            // A caller with its own connection to the target supplies the load.
            loadTarget ??= id => target.LoadHolonAsync(id, loadChildren: false);
            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();
                last = id;
                if (skip?.Contains(id) == true)
                {
                    skipped.Add(id);
                    continue;
                }
                await Task.Delay(options.Pause, cancellationToken).ConfigureAwait(false);
                var (sourceFailed, holon) = await LoadAsync(source, id).ConfigureAwait(false);
                if (sourceFailed)
                {
                    failed.Add(new(id, "SOURCE_UNREADABLE"));
                    continue;
                }
                var (targetFailed, replica) = await LoadAsync(loadTarget, id).ConfigureAwait(false);
                if (targetFailed)
                {
                    failed.Add(new(id, "TARGET_UNREADABLE"));
                    continue;
                }
                if (holon == null || holon.IsDeleted)
                {
                    // A live copy of a deleted record is stale.
                    if (replica != null && !replica.IsDeleted) different.Add(id);
                    else deleted++;
                    continue;
                }
                if (replica != null)
                {
                    if (replica.VersionId == holon.VersionId && !replica.IsDeleted) verified.Add(id);
                    else different.Add(id);
                    continue;
                }
                missing.Add(id);
                if (!options.Apply || options.RequireConfirmation && !options.ConfirmedIds.Contains(id)) continue;

                try
                {
                    var request = new CommittedHolonReplicaRequest(OperationId(options.TargetAuthority, holon),
                        options.SourceId, options.SourceAuthority, options.OperatorId, ConditionalHolonOperation.Save,
                        new[] { holon }, saveChildren: false);
                    var applied = await initialize(request, cancellationToken).ConfigureAwait(false);
                    if (applied == null || applied.IsError) failed.Add(new(id, applied?.ErrorCode ?? "NO_RESULT"));
                    else
                    {
                        copied++;
                        verified.Add(id);
                    }
                }
                catch (Exception cause) when (cause is ArgumentException or System.IO.InvalidDataException)
                {
                    // For example a record with no committed source revision; it is reported and the run carries on.
                    failed.Add(new(id, "SOURCE_NOT_REPLICABLE"));
                }
            }
            var unknown = options.ConfirmedIds?.Except(ids).ToList() ?? new List<Guid>();
            return new(ids.Count, copied, deleted, missing, verified, different, skipped, failed, unknown, last,
                ids.Count < options.Limit);
        }

        /// <summary>A record that is not there is not a failed read.</summary>
        internal static Task<(bool Failed, IHolon Record)> LoadAsync(IOASISStorageProvider store, Guid id)
            => LoadAsync(holonId => store.LoadHolonAsync(holonId, loadChildren: false), id);

        internal static async Task<(bool Failed, IHolon Record)> LoadAsync(Func<Guid, Task<OASISResult<IHolon>>> load, Guid id)
        {
            var loaded = await load(id).ConfigureAwait(false);
            if (loaded?.Result != null) return (false, loaded.Result);
            return (loaded == null || loaded.IsError && loaded.ErrorCode != OASISResultErrorCodes.RecordNotFound, null);
        }

        /// <summary>The same record revision to the same kind of target is one operation, so a repeated run replays its receipt.</summary>
        private static Guid OperationId(ProviderType target, IHolon holon)
            => new(SHA256.HashData(Encoding.UTF8.GetBytes($"replica-backfill|{target}|{holon.Id:N}|{holon.VersionId:N}")).Take(16).ToArray());
    }
}

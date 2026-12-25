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

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    public sealed record ReplicaBackfillOptions(Guid OperatorId, string SourceId, ProviderType SourceAuthority,
        ProviderType TargetAuthority, DateTime WrittenBeforeUtc, bool Apply, int Limit, TimeSpan Pause, Guid After,
        IReadOnlyCollection<Guid> ConfirmedIds = null);

    public sealed record ReplicaBackfillFailure(Guid Id, string Code);

    /// <summary>LastId is the cursor for the next run; Finished says there is nothing after it.</summary>
    public sealed record ReplicaBackfillReport(int Examined, int Missing, int Copied, int Present, int Deleted, int TooNew,
        IReadOnlyList<ReplicaBackfillFailure> Failed, Guid LastId, bool Finished, IReadOnlyList<Guid> MissingIds)
    {
        public string Warning => MissingIds.Count == 0 ? null
            : "The target does not have the records in MissingIds. It cannot tell a record it never had from one deleted "
              + "there, so any of them may have been deleted on the target. Copy only ids you have checked, in ConfirmedIds.";
    }

    /// <summary>
    /// Copies records that replication has never sent because they have not been written since it was switched on.
    /// Run by an operator, never by the host. A run is bounded by Limit, paced by Pause and resumed from LastId; a dry run
    /// only counts and lists. Only ids the operator has confirmed are copied, each as a first copy. Records written at or after the switch are left to their own outbox obligations, so the backfill
    /// never races the dispatcher.
    /// </summary>
    public static class ReplicaBackfill
    {
        public const int MaxLimit = 1000;

        public static async Task<ReplicaBackfillReport> RunAsync(ReplicaBackfillOptions options,
            Func<Guid, int, CancellationToken, Task<IReadOnlyList<Guid>>> listIds, IOASISStorageProvider source,
            IOASISStorageProvider target, CancellationToken cancellationToken = default, IReadOnlyCollection<Guid> awaitingDelivery = null,
            IReadOnlyCollection<Guid> refused = null, Func<Guid, int, CancellationToken, Task> retireRefused = null)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(listIds);
            if (options.OperatorId == Guid.Empty || options.Limit < 1 || options.Limit > MaxLimit
                || options.WrittenBeforeUtc.Kind != DateTimeKind.Utc || options.WrittenBeforeUtc > DateTime.UtcNow)
                throw new ArgumentException("A backfill needs an operator, a limit of 1 to 1000 and a past UTC cut-off.");
            if (target is not ICommittedHolonReplicaInitializationStorageProvider receiver)
                throw new ArgumentException("The target cannot take a first copy, so it is not ready for hosted sync.");
            if (options.Apply && (options.ConfirmedIds == null || options.ConfirmedIds.Count == 0))
                throw new ArgumentException("Copying needs the ids confirmed from a dry run.");

            var ids = await listIds(options.After, options.Limit, cancellationToken).ConfigureAwait(false);
            int missing = 0, copied = 0, present = 0, deleted = 0, tooNew = 0;
            var failed = new List<ReplicaBackfillFailure>();
            var missingIds = new List<Guid>();
            var last = options.After;
            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();
                last = id;
                if (awaitingDelivery?.Contains(id) == true)
                {
                    failed.Add(new(id, "AWAITING_DELIVERY"));
                    continue;
                }
                var record = await source.LoadHolonAsync(id, loadChildren: false).ConfigureAwait(false);
                if (record.IsError || record.Result == null)
                {
                    failed.Add(new(id, "SOURCE_UNREADABLE"));
                    continue;
                }
                var holon = record.Result;
                if (holon.IsDeleted)
                {
                    deleted++;
                    continue;
                }
                var written = holon.ModifiedDate > holon.CreatedDate ? holon.ModifiedDate : holon.CreatedDate;
                // Stored dates without a kind are UTC.
                if (written.Kind == DateTimeKind.Unspecified) written = DateTime.SpecifyKind(written, DateTimeKind.Utc);
                // A record delivery refused is not being handled by delivery, however new it is.
                var held = refused?.Contains(id) == true;
                if (!held && written.ToUniversalTime() >= options.WrittenBeforeUtc)
                {
                    tooNew++;
                    continue;
                }
                var replica = await target.LoadHolonAsync(id, loadChildren: false).ConfigureAwait(false);
                var confirmed = options.Apply && options.ConfirmedIds.Contains(id);
                // A run stopped between copying and retiring finds the record present; its receipt replays below.
                if (replica.Result != null && !(confirmed && held))
                {
                    present++;
                    continue;
                }
                if (replica.Result == null)
                {
                    missing++;
                    missingIds.Add(id);
                }
                if (!confirmed) continue;

                try
                {
                    var request = new CommittedHolonReplicaRequest(OperationId(options.TargetAuthority, holon),
                        options.SourceId, options.SourceAuthority, options.OperatorId, ConditionalHolonOperation.Save,
                        new[] { holon }, saveChildren: false);
                    var applied = await receiver.InitializeCommittedHolonReplicaAsync(request, cancellationToken).ConfigureAwait(false);
                    if (applied.IsError) failed.Add(new(id, applied.ErrorCode));
                    else
                    {
                        if (replica.Result == null) copied++;
                        else present++;
                        if (held && retireRefused != null) await retireRefused(id, holon.Version, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (Exception cause) when (cause is ArgumentException or System.IO.InvalidDataException)
                {
                    // For example a record with no committed source revision; it is reported and the run carries on.
                    failed.Add(new(id, "SOURCE_NOT_REPLICABLE"));
                }
                await Task.Delay(options.Pause, cancellationToken).ConfigureAwait(false);
            }
            return new(ids.Count, missing, copied, present, deleted, tooNew, failed, last, ids.Count < options.Limit, missingIds);
        }

        /// <summary>The same record revision to the same kind of target is one operation, so a repeated run replays its receipt.</summary>
        private static Guid OperationId(ProviderType target, IHolon holon)
            => new(SHA256.HashData(Encoding.UTF8.GetBytes($"replica-backfill|{target}|{holon.Id:N}|{holon.VersionId:N}")).Take(16).ToArray());
    }
}

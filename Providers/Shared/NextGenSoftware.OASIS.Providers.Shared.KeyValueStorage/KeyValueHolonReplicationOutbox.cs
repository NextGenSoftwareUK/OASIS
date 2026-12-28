using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>Lease-fenced delivery state for the obligations an atomic key-value store enrolls with its writes.
    /// Each mutation is one commit conditional on what was observed.</summary>
    public sealed class KeyValueHolonReplicationOutbox : IHolonReplicationRouteInventoryOutbox
    {
        private readonly AtomicKeyValueStorageProviderBase _source;
        private readonly IHyperDriveClock _clock;
        private readonly CosmicStorageIdentity _expectedSource;

        public KeyValueHolonReplicationOutbox(AtomicKeyValueStorageProviderBase source, IHyperDriveClock clock = null,
            CosmicStorageIdentity expectedSource = null)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _clock = clock ?? new SystemHyperDriveClock();
            _expectedSource = expectedSource;
        }

        private IAtomicKeyValueBackend Store => _source.AtomicStore;
        private string Prefix => _source.OutboxKeyPrefix;

        public Task<OASISResult<HolonDeliveryClaim>> ClaimNextAsync(string targetId, string workerId, TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
            => Execute(async () =>
            {
                ValidateIdentity(targetId); ValidateIdentity(workerId); ValidateDuration(leaseDuration);
                var binding = await ValidateSourceAsync(cancellationToken);
                var (index, _) = await KeyValueOutboxDocuments.ReadIndexAsync(Store, Prefix, cancellationToken);
                if (!index.Targets.TryGetValue(targetId, out var sequences))
                    return new OASISResult<HolonDeliveryClaim> { Message = "No unfinished obligation exists for this target." };
                var now = Now(); var until = now.Add(leaseDuration);
                var blocked = new HashSet<Guid>(); var headHeld = false;
                foreach (var sequence in sequences.Take(HolonDeliveryOrdering.Window))
                {
                    var (entry, observation) = await RequireEntryAsync(sequence, targetId, cancellationToken);
                    var state = State(entry);
                    if (state == HolonDeliveryState.Completed) continue; // Finished after the index was read.
                    var held = state == HolonDeliveryState.ReconciliationRequired;
                    HashSet<Guid> named;
                    // A held obligation that cannot be read might name any record, so nothing passes it.
                    try
                    {
                        ValidatePayload(entry);
                        named = HolonDeliveryOrdering.Records(entry.Payload, targetId);
                    }
                    catch (InvalidDataException) when (held) { headHeld |= blocked.Count == 0; break; }
                    headHeld |= held && blocked.Count == 0;
                    if (held || state == HolonDeliveryState.InFlight && entry.LeaseUntil > now.Ticks || entry.NextAttempt > now.Ticks
                        || named.Overlaps(blocked))
                    {
                        blocked.UnionWith(named);
                        continue;
                    }
                    entry.State = HolonDeliveryState.InFlight.ToString();
                    entry.Attempts = checked(entry.Attempts + 1);
                    entry.Lease = Guid.NewGuid(); entry.Worker = workerId; entry.LeaseUntil = until.Ticks;
                    await CommitAsync(entry, observation, binding, null, cancellationToken);
                    return new OASISResult<HolonDeliveryClaim>(new HolonDeliveryClaim(entry.Sequence, entry.Operation, targetId,
                        workerId, entry.Lease, entry.Payload, entry.Attempts, until));
                }
                return new OASISResult<HolonDeliveryClaim> { Message = headHeld
                    ? "The oldest target obligation requires reconciliation." : "The oldest target obligation is leased or not yet due." };
            }, cancellationToken);

        public Task<OASISResult<bool>> RenewAsync(HolonDeliveryClaim claim, TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
            => Execute(async () =>
            {
                ValidateClaim(claim); ValidateDuration(leaseDuration);
                var binding = await ValidateSourceAsync(cancellationToken);
                var now = Now();
                var (entry, observation) = await ReadOwnedAsync(claim, now, cancellationToken);
                if (entry == null) return LeaseLost();
                entry.LeaseUntil = Math.Max(entry.LeaseUntil, now.Add(leaseDuration).Ticks);
                await CommitAsync(entry, observation, binding, null, cancellationToken);
                return new OASISResult<bool>(true);
            }, cancellationToken);

        public Task<OASISResult<bool>> FinishAsync(HolonDeliveryClaim claim, HolonDeliveryOutcome outcome, string errorCode = null,
            string message = null, DateTime? nextAttemptUtc = null, CancellationToken cancellationToken = default)
            => FinishCoreAsync(claim, outcome, null, errorCode, message, nextAttemptUtc, cancellationToken);

        public Task<OASISResult<bool>> FinishWithRecoveryAsync(HolonDeliveryClaim claim, HolonDeliveryOutcome outcome,
            HolonDeliveryRecoveryEvidence recoveryEvidence, string errorCode = null, string message = null,
            DateTime? nextAttemptUtc = null, CancellationToken cancellationToken = default)
            => FinishCoreAsync(claim, outcome, recoveryEvidence ?? throw new ArgumentNullException(nameof(recoveryEvidence)),
                errorCode, message, nextAttemptUtc, cancellationToken);

        private Task<OASISResult<bool>> FinishCoreAsync(HolonDeliveryClaim claim, HolonDeliveryOutcome outcome,
            HolonDeliveryRecoveryEvidence recoveryEvidence, string errorCode, string message, DateTime? nextAttemptUtc,
            CancellationToken cancellationToken)
            => Execute(async () =>
            {
                ValidateClaim(claim);
                if (recoveryEvidence?.RequiresNativeReconciliation == true && outcome != HolonDeliveryOutcome.ReconciliationRequired)
                    throw new ArgumentException("Native reconciliation evidence cannot be completed or retried automatically.");
                var binding = await ValidateSourceAsync(cancellationToken);
                var now = Now();
                if (!Enum.IsDefined(typeof(HolonDeliveryOutcome), outcome)) throw new ArgumentException("A defined delivery outcome is required.");
                if (outcome == HolonDeliveryOutcome.Completed && (errorCode != null || message != null || nextAttemptUtc != null)
                    || outcome != HolonDeliveryOutcome.Completed && (string.IsNullOrWhiteSpace(errorCode) || errorCode.Length > 128 || message?.Length > 4096)
                    || outcome == HolonDeliveryOutcome.Retry && (!nextAttemptUtc.HasValue || nextAttemptUtc.Value.Kind != DateTimeKind.Utc || nextAttemptUtc.Value <= now)
                    || outcome == HolonDeliveryOutcome.ReconciliationRequired && nextAttemptUtc.HasValue)
                    throw new ArgumentException("Delivery diagnostics and retry time must match the declared outcome.");
                var (entry, observation) = await ReadOwnedAsync(claim, now, cancellationToken);
                if (entry == null) return LeaseLost();
                entry.State = outcome == HolonDeliveryOutcome.Retry ? HolonDeliveryState.Pending.ToString() : outcome.ToString();
                entry.Lease = Guid.Empty; entry.Worker = null; entry.LeaseUntil = 0;
                entry.NextAttempt = nextAttemptUtc?.Ticks ?? 0;
                entry.ErrorCode = errorCode; entry.Message = message;
                entry.CompletedAt = outcome == HolonDeliveryOutcome.Completed ? now.Ticks : 0;
                entry.Evidence = recoveryEvidence == null ? null : HolonRecoveryEvidenceJson.Write(recoveryEvidence);
                entry.EvidenceDigest = entry.Evidence == null ? null : HolonRecoveryEvidenceJson.Digest(entry.Evidence);
                KeyValueChange unqueue = null;
                if (outcome == HolonDeliveryOutcome.Completed)
                {
                    var (index, indexObservation) = await KeyValueOutboxDocuments.ReadIndexAsync(Store, Prefix, cancellationToken);
                    if (indexObservation == null || !index.Targets.TryGetValue(entry.Target, out var sequences) || !sequences.Remove(entry.Sequence))
                    {
                        // The index can only lack it if another finish won; the entry condition below then rejects this one.
                        return LeaseLost();
                    }
                    if (sequences.Count == 0) index.Targets.Remove(entry.Target);
                    unqueue = KeyValueChange.Replace(KeyValueOutboxDocuments.IndexKey(Prefix),
                        KeyValueOutboxDocuments.Write(index), indexObservation.Revision);
                }
                await CommitAsync(entry, observation, binding, unqueue, cancellationToken);
                return new OASISResult<bool>(true);
            }, cancellationToken);

        public Task<OASISResult<HolonDeliveryInspection>> InspectAsync(long sequence, CancellationToken cancellationToken = default)
            => Execute(async () =>
            {
                if (sequence <= 0) throw new ArgumentOutOfRangeException(nameof(sequence));
                await ValidateSourceAsync(cancellationToken);
                var (entry, _) = await KeyValueOutboxDocuments.ReadEntryAsync(Store, Prefix, sequence, cancellationToken);
                return entry == null ? NoObligation() : new OASISResult<HolonDeliveryInspection>(Inspect(entry, false));
            }, cancellationToken);

        public Task<OASISResult<HolonDeliveryInspection>> PeekNextAsync(string targetId, CancellationToken cancellationToken = default)
            => Execute(async () =>
            {
                ValidateIdentity(targetId);
                await ValidateSourceAsync(cancellationToken);
                var (index, _) = await KeyValueOutboxDocuments.ReadIndexAsync(Store, Prefix, cancellationToken);
                var head = index.Targets.TryGetValue(targetId, out var sequences) ? await HeadAsync(targetId, sequences, cancellationToken) : null;
                return head == null ? NoObligation() : new OASISResult<HolonDeliveryInspection>(head);
            }, cancellationToken);

        public Task<OASISResult<HolonReplicationRoutePage>> ReadRouteHeadsAsync(int pageSize = 64, string afterTargetId = null,
            CancellationToken cancellationToken = default)
            => Execute(async () =>
            {
                HolonReplicationRoutePage.ValidateRequest(pageSize, afterTargetId);
                await ValidateSourceAsync(cancellationToken);
                var (index, _) = await KeyValueOutboxDocuments.ReadIndexAsync(Store, Prefix, cancellationToken);
                var targets = index.Targets.Keys
                    .Where(target => afterTargetId == null || HolonReplicationRoutePage.CompareTargetIds(target, afterTargetId) > 0)
                    .ToList();
                targets.Sort(HolonReplicationRoutePage.CompareTargetIds);
                var heads = new List<HolonDeliveryInspection>();
                foreach (var target in targets)
                {
                    var head = await HeadAsync(target, index.Targets[target], cancellationToken);
                    if (head != null) heads.Add(head);
                    if (heads.Count > pageSize) break;
                }
                return new OASISResult<HolonReplicationRoutePage>(
                    new HolonReplicationRoutePage(heads.Take(pageSize), heads.Count > pageSize));
            }, cancellationToken);

        private async Task<HolonDeliveryInspection> HeadAsync(string targetId, IEnumerable<long> sequences, CancellationToken token)
        {
            foreach (var sequence in sequences)
            {
                var (entry, _) = await RequireEntryAsync(sequence, targetId, token);
                if (State(entry) != HolonDeliveryState.Completed) return Inspect(entry, true);
            }
            return null;
        }

        private async Task<(KeyValueOutboxEntry Entry, KeyValueObservation Observation)> RequireEntryAsync(long sequence, string targetId,
            CancellationToken token)
        {
            var found = await KeyValueOutboxDocuments.ReadEntryAsync(Store, Prefix, sequence, token);
            if (found.Entry == null || found.Entry.Target != targetId)
                throw new InvalidDataException("The outbox index names an obligation that is missing or belongs to another target.");
            return found;
        }

        private async Task<(KeyValueOutboxEntry Entry, KeyValueObservation Observation)> ReadOwnedAsync(HolonDeliveryClaim claim,
            DateTime now, CancellationToken token)
        {
            var (entry, observation) = await KeyValueOutboxDocuments.ReadEntryAsync(Store, Prefix, claim.Sequence, token);
            return entry != null && entry.Operation == claim.OperationId && entry.Target == claim.TargetId
                && State(entry) == HolonDeliveryState.InFlight && entry.Lease == claim.LeaseToken && entry.Worker == claim.WorkerId
                && entry.LeaseUntil > now.Ticks ? (entry, observation) : (null, null);
        }

        private Task CommitAsync(KeyValueOutboxEntry entry, KeyValueObservation observation, KeyValueChange binding,
            KeyValueChange indexChange, CancellationToken token)
        {
            var changes = new List<KeyValueChange> { KeyValueChange.Replace(KeyValueOutboxDocuments.EntryKey(Prefix, entry.Sequence),
                KeyValueOutboxDocuments.Write(entry), observation.Revision) };
            if (binding != null) changes.Add(binding);
            if (indexChange != null) changes.Add(indexChange);
            token.ThrowIfCancellationRequested();
            return Store.CommitAsync(changes, token);
        }

        private HolonDeliveryInspection Inspect(KeyValueOutboxEntry entry, bool verifyPayload)
        {
            var state = State(entry);
            var evidence = HolonRecoveryEvidenceJson.ReadStored(entry.Evidence, entry.EvidenceDigest, state);
            var route = verifyPayload ? ValidatePayload(entry) : null;
            return new HolonDeliveryInspection(entry.Sequence, entry.Operation, entry.Target, state, entry.Attempts,
                entry.ErrorCode, entry.Message, evidence, route);
        }

        private HolonReplicationRouteBinding ValidatePayload(KeyValueOutboxEntry entry)
        {
            if (entry.Payload == null || KeyValueOutboxDocuments.PayloadDigest(entry.Payload) != entry.Digest)
                throw new InvalidDataException("The frozen outbox payload digest differs.");
            var delivery = CommittedHolonReplicaPayload.ReadForTarget(entry.Payload, entry.Target);
            if (delivery.OperationId != entry.Operation || delivery.SourceId != entry.Source
                || delivery.SourceAuthority != _source.OutboxAuthority || entry.Authority != _source.OutboxAuthority.ToString()
                || delivery.ActorId != entry.Actor)
                throw new InvalidDataException("The frozen outbox payload disagrees with its enrollment.");
            return delivery.NativeRoutes.SingleOrDefault(route => route.TargetId == entry.Target);
        }

        private static HolonDeliveryState State(KeyValueOutboxEntry entry)
            => Enum.TryParse<HolonDeliveryState>(entry.State, out var state) && state.ToString() == entry.State
                ? state : throw new InvalidDataException("Invalid outbox delivery state.");

        /// <summary>The condition that keeps the store identity unchanged in a mutation; null when this outbox is not bound.</summary>
        private async Task<KeyValueChange> ValidateSourceAsync(CancellationToken token)
        {
            if (_expectedSource == null) return null;
            CosmicStorageIdentity actual; KeyValueObservation observation;
            try { (actual, observation) = await _source.ReadIdentityAsync(token); }
            catch (InvalidDataException cause)
            {
                throw new SourceBindingException("COSMIC_OUTBOX_SOURCE_STORAGE_BINDING_INVALID",
                    "The native outbox source identity cannot be verified; no delivery state was changed.", cause);
            }
            if (actual.BindingFingerprint != _expectedSource.BindingFingerprint)
                throw new SourceBindingException("COSMIC_OUTBOX_SOURCE_STORAGE_BINDING_MISMATCH",
                    "The outbox source differs from the enrolled native store; no delivery state was changed.");
            return KeyValueChange.Unchanged(_source.OutboxIdentityKey, observation.Revision);
        }

        private sealed class SourceBindingException(string code, string message, Exception cause = null)
            : InvalidOperationException(message, cause)
        {
            internal string Code { get; } = code;
        }

        private static async Task<OASISResult<T>> Execute<T>(Func<Task<OASISResult<T>>> action, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                for (var attempt = 1; ; attempt++)
                {
                    // A rejected commit changed nothing, so the decision is made again from new observations.
                    try { return await action(); }
                    catch (StorageLifecycleConflictException) when (attempt < KeyValueOutboxDocuments.Attempts) { }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                return new OASISResult<T> { IsError = true, ErrorCount = 1, Message = error.Message, Exception = error,
                    ErrorCode = error is SourceBindingException binding ? binding.Code
                        : error is InvalidDataException ? "COSMIC_OUTBOX_CORRUPT" : "COSMIC_OUTBOX_OPERATION_FAILED" };
            }
        }

        private static OASISResult<bool> LeaseLost() => new()
        {
            IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_OUTBOX_LEASE_LOST",
            Message = "The obligation is no longer owned by this unexpired lease."
        };

        private static OASISResult<HolonDeliveryInspection> NoObligation() => new() { Message = "No matching delivery obligation exists." };

        private DateTime Now()
        {
            var now = _clock.UtcNow;
            return now.Kind == DateTimeKind.Utc ? now : throw new InvalidOperationException("The outbox clock must return UTC.");
        }

        private static void ValidateDuration(TimeSpan duration)
        {
            if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(1))
                throw new ArgumentOutOfRangeException(nameof(duration), "A positive lease of at most one hour is required.");
        }

        private static void ValidateIdentity(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Length > 256)
                throw new ArgumentException("A stable identity of at most 256 characters is required.");
        }

        private static void ValidateClaim(HolonDeliveryClaim claim)
        {
            if (claim == null || claim.Sequence <= 0 || claim.OperationId == Guid.Empty || claim.LeaseToken == Guid.Empty)
                throw new ArgumentException("A valid fenced delivery claim is required.");
            ValidateIdentity(claim.TargetId); ValidateIdentity(claim.WorkerId);
        }
    }
}

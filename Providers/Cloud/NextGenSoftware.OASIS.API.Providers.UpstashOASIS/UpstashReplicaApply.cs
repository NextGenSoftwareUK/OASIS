using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS;

public partial class UpstashOASIS : IBoundCommittedHolonReplicaStorageProvider
{
    public OASISResult<IEnumerable<IHolon>> ApplyCommittedHolonReplica(CommittedHolonReplicaRequest request)
        => ApplyCommittedHolonReplicaAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<IEnumerable<IHolon>>> ApplyCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CancellationToken cancellationToken = default)
        => ApplyUpstashReplicaAsync(request, null, cancellationToken);

    public OASISResult<IEnumerable<IHolon>> ApplyBoundCommittedHolonReplica(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage)
        => ApplyBoundCommittedHolonReplicaAsync(request, expectedStorage).GetAwaiter().GetResult();

    public Task<OASISResult<IEnumerable<IHolon>>> ApplyBoundCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
        => ApplyUpstashReplicaAsync(request, expectedStorage ?? throw new ArgumentNullException(nameof(expectedStorage)),
            cancellationToken);

    private async Task<OASISResult<IEnumerable<IHolon>>> ApplyUpstashReplicaAsync(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity? expectedStorage, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            CommittedHolonReplicaPlan.ValidateNativeDestination(request, expectedStorage);
            var plan = CommittedHolonReplicaPlan.Create(request, ReplicaAuthority);
            if (!IsProviderActivated)
                throw new InvalidOperationException("Activate the enrolled Upstash database before applying a replica.");
            if (expectedStorage == null)
            {
                var captured = await CaptureStorageIdentityAsync(token).ConfigureAwait(false);
                if (captured.IsError)
                    return ReplicaFailure(captured.ErrorCode, captured.Message, captured.Exception);
            }
            var identity = await ReplicaObservations.ReadObservedAsync(ReplicaIdentityKey, token).ConfigureAwait(false);
            if (expectedStorage != null && ReplicaIdentity(identity).BindingFingerprint != expectedStorage.BindingFingerprint)
                return ReplicaFailure("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH", "The Upstash database differs from the enrolled store.");

            var identityCheck = new AtomicKeyValueChange(ReplicaIdentityKey, identity!.Revision, AtomicKeyValueAction.Check);
            var receiptKey = ReplicaReceiptKey(plan.OperationId);
            var receipt = await ReplicaObservations.ReadObservedAsync(receiptKey, token).ConfigureAwait(false);
            if (receipt != null)
            {
                var persisted = DecodeReplicaReceipt(receipt.Value);
                if (persisted.Fingerprint != plan.Fingerprint)
                    return ReplicaFailure("COSMIC_REPLICA_ACKNOWLEDGEMENT_INVALID", "The Upstash receipt belongs to another request.");
                if (!await _private.ApplyAtomicChangesAsync(new[] { identityCheck,
                    new AtomicKeyValueChange(receiptKey, receipt.Revision, AtomicKeyValueAction.Check) }, token).ConfigureAwait(false))
                    return ReplicaFailure("COSMIC_REPLICA_COMPARE_CONFLICT", "The Upstash store identity or receipt changed during replay.");
                return ConditionalHolonAcknowledgement.Create(ConditionalHolonReceipt.Read(persisted.Result, plan), plan.Operation);
            }

            var changes = new List<AtomicKeyValueChange> { identityCheck };
            var records = new Dictionary<Guid, IHolon>();
            foreach (var node in plan.Nodes.OrderBy(node => node.Snapshot.Id))
            {
                var snapshot = node.Snapshot;
                var recordKey = HolonKey(snapshot.Id);
                var headKey = KeyPrefix + "replica/head/" + snapshot.Id.ToString("N");
                var observed = await ReplicaObservations.ReadObservedAsync(recordKey, token).ConfigureAwait(false);
                var head = await ReplicaObservations.ReadObservedAsync(headKey, token).ConfigureAwait(false);
                var current = observed == null ? null : OasisJson.DeserializeStored<Holon>(observed.Value)
                    ?? throw new InvalidDataException("An observed Upstash replica record cannot be read.");
                if (head != null)
                {
                    var persisted = JsonSerializer.Deserialize<UpstashReplicaHead>(head.Value)
                        ?? throw new InvalidDataException("An observed Upstash replica head cannot be read.");
                    var evidence = HolonReplicaHeadRecord.Read(snapshot.Id, ReplicaAuthority, persisted.SourceId,
                        persisted.SourceAuthority, persisted.Snapshot, persisted.Digest, persisted.Revision,
                        persisted.HardDeleted).Evidence;
                    HolonReplicaHeadRecord.ValidateCurrent(snapshot.Id, ReplicaAuthority, current, evidence);
                    if (evidence.SourceId != plan.SourceId || evidence.SourceAuthority != plan.SourceAuthority ||
                        evidence.VersionId != snapshot.PreviousVersionId || evidence.Version != snapshot.Version - 1)
                        return ReplicaFailure("COSMIC_REPLICA_LINEAGE_CONFLICT", "The Upstash lineage differs from the committed source.");
                }
                else if (current != null || snapshot.Version != 1)
                    return ReplicaFailure("COSMIC_REPLICA_LINEAGE_CONFLICT", "The Upstash replica requires an initial source revision.");

                snapshot.ProviderUniqueStorageKey ??= new();
                snapshot.ProviderUniqueStorageKey[ReplicaAuthority] = snapshot.Id.ToString("D");
                snapshot.PreviousVersionProviderUniqueStorageKey?.Remove(ReplicaAuthority);
                snapshot.ProviderMetaData?.Remove(ReplicaAuthority);
                var revision = Guid.NewGuid();
                CosmicConcurrency.SetProviderRevisionId(snapshot, ReplicaAuthority, revision);
                snapshot.InstanceSavedOnProviderType = new NextGenSoftware.Utilities.EnumValue<Core.Enums.ProviderType>(ReplicaAuthority);
                var stored = OasisJson.DeserializeStored<Holon>(OasisJson.Serialize(snapshot))
                    ?? throw new InvalidDataException("The Upstash replica snapshot cannot be materialized.");
                plan.ValidateAcknowledgedRecord(stored);
                var hardDelete = plan.Operation == ConditionalHolonOperation.HardDelete;
                await AppendRecordChangesAsync(changes, recordKey, observed, current, stored, hardDelete, token).ConfigureAwait(false);
                var payload = StoredRecordJson.Serialize<IHolon>(stored);
                var next = new UpstashReplicaHead(plan.SourceId, plan.SourceAuthority.ToString(), payload,
                    HolonRecoveryEvidenceJson.Digest(payload), revision.ToString("D"), hardDelete);
                changes.Add(new AtomicKeyValueChange(headKey, head?.Revision, AtomicKeyValueAction.Put, JsonSerializer.Serialize(next)));
                records.Add(stored.Id, stored);
            }

            foreach (var edge in plan.ChildIds)
                records[edge.Key].Children = edge.Value.Select(id => records[id]).ToList();
            var result = ConditionalHolonReceipt.Write(plan.RootIds.Select(id => records[id]).ToArray(), plan);
            var acknowledged = ConditionalHolonReceipt.Read(result, plan);
            changes.Add(new AtomicKeyValueChange(receiptKey, null, AtomicKeyValueAction.Put,
                JsonSerializer.Serialize(new UpstashReplicaReceipt(plan.Fingerprint, result))));
            if (!await _private.ApplyAtomicChangesAsync(changes, token).ConfigureAwait(false))
                return ReplicaFailure("COSMIC_REPLICA_COMPARE_CONFLICT", "The Upstash replica state changed before the commit.");
            return ConditionalHolonAcknowledgement.Create(acknowledged, plan.Operation);
        }
        catch (UpstashMutationReconciliationException cause)
        {
            return ReplicaFailure("COSMIC_CONDITIONAL_RECONCILIATION_REQUIRED",
                "The Upstash replica write requires reconciliation against the original operation receipt.",
                new UpstashReplicaReconciliationException(request.OperationId, cause));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            return ReplicaFailure("COSMIC_REPLICA_WRITE_FAILED", "Upstash replica apply failed.", cause);
        }
    }

    private async Task AppendRecordChangesAsync(List<AtomicKeyValueChange> changes, string recordKey,
        KeyValueObservation? observed, Holon? current, Holon stored, bool hardDelete, CancellationToken token)
    {
        if (hardDelete)
        {
            if (observed == null)
                throw new InvalidDataException("The Upstash replica cannot delete a missing committed record.");
            changes.Add(new AtomicKeyValueChange(recordKey, observed.Revision, AtomicKeyValueAction.Delete));
            foreach (var key in await _private.ListKeysAsync(VersionPrefix(recordKey), token).ConfigureAwait(false))
            {
                var archived = await ReplicaObservations.ReadObservedAsync(key, token).ConfigureAwait(false);
                if (archived != null)
                    changes.Add(new AtomicKeyValueChange(key, archived.Revision, AtomicKeyValueAction.Delete));
            }
        }
        else
        {
            changes.Add(new AtomicKeyValueChange(recordKey, observed?.Revision, AtomicKeyValueAction.Put, OasisJson.Serialize<IHolon>(stored)));
            if (IsVersionControlEnabled && current != null)
            {
                var key = VersionKey(recordKey, current.Version);
                var archived = await ReplicaObservations.ReadObservedAsync(key, token).ConfigureAwait(false);
                if (archived != null && archived.Value != observed!.Value)
                    throw new InvalidDataException("An Upstash archive already contains a different revision.");
                changes.Add(new AtomicKeyValueChange(key, archived?.Revision,
                    archived == null ? AtomicKeyValueAction.Put : AtomicKeyValueAction.Check,
                    archived == null ? observed!.Value : null));
            }
        }
        var oldParent = current?.ParentHolonId ?? Guid.Empty;
        if (oldParent != Guid.Empty && (hardDelete || oldParent != stored.ParentHolonId))
        {
            var key = ParentKey(oldParent, stored.Id);
            var item = await ReadReplicaIndexAsync(key, stored.Id, token).ConfigureAwait(false);
            if (item != null)
                changes.Add(new AtomicKeyValueChange(key, item.Revision, AtomicKeyValueAction.Delete));
        }
        if (!hardDelete && stored.ParentHolonId != Guid.Empty)
        {
            var key = ParentKey(stored.ParentHolonId, stored.Id);
            var item = await ReadReplicaIndexAsync(key, stored.Id, token).ConfigureAwait(false);
            changes.Add(new AtomicKeyValueChange(key, item?.Revision, AtomicKeyValueAction.Put, stored.Id.ToString("D")));
        }
    }

    private async Task<KeyValueObservation?> ReadReplicaIndexAsync(string key, Guid record, CancellationToken token)
    {
        var current = await ReplicaObservations.ReadObservedAsync(key, token).ConfigureAwait(false);
        if (current != null && (!Guid.TryParse(current.Value, out var id) || id != record))
            throw new InvalidDataException("An Upstash parent index belongs to a different record.");
        return current;
    }

    private static OASISResult<IEnumerable<IHolon>> ReplicaFailure(string code, string message, Exception? cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

    private sealed record UpstashReplicaHead(string SourceId, string SourceAuthority, string Snapshot, string Digest,
        string Revision, bool HardDeleted);

    private sealed class UpstashReplicaReconciliationException(Guid operationId, Exception cause)
        : Exception("An Upstash atomic replica write must be reconciled against its original receipt.", cause),
            INativeMutationReconciliationRequired
    {
        public Guid OperationId { get; } = operationId;
        public string OriginalTransactionId => string.Empty;
    }
}

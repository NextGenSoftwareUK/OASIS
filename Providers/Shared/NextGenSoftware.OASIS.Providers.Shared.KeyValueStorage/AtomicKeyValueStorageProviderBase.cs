using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>Conditional holon writes and committed-replica receipt over a store that changes several keys as one
    /// (<see cref="IAtomicKeyValueBackend"/>). Records, links, history, replica heads and the operation receipt are
    /// written in one commit whose conditions are the observations the decision was made from.
    /// A write can also enroll per-target delivery obligations in the same commit.
    /// Not yet offered: first-copy baselines, head audit and concrete type routes.</summary>
    public abstract partial class AtomicKeyValueStorageProviderBase : KeyValueStorageProviderBase, IConditionalHolonStorageProvider,
        IBoundCommittedHolonReplicaStorageProvider, ICommittedHolonReplicaReceiptStorageProvider, ICosmicStorageIdentityProvider
    {
        protected AtomicKeyValueStorageProviderBase(IKeyValueBackend backend, string keyPrefix = "oasis/") : base(backend, keyPrefix) { }

        /// <summary>Credential-free name of the server and database holding the records.</summary>
        protected abstract string StorageEndpoint { get; }

        private IAtomicKeyValueBackend Store => Backend as IAtomicKeyValueBackend
            ?? throw new NotSupportedException("This transport cannot change several keys as one.");

        private string ReceiptKey(Guid operationId) => $"{KeyPrefix}receipt/{operationId:N}";
        private string HeadKey(Guid id) => $"{KeyPrefix}replica-head/{id:N}";
        private string IdentityKey => $"{KeyPrefix}store-identity";

        protected override void StampProviderRevision(IHolon stored)
            => CosmicConcurrency.SetProviderRevisionId(stored, StorageType, Guid.NewGuid());

        protected override void PublishProviderRevision(IHolon caller, IHolon stored)
            => CosmicConcurrency.SetProviderRevisionId(caller, StorageType,
                CosmicConcurrency.GetProviderRevisionId(stored, StorageType).Value);

        #region Store identity

        public async Task<OASISResult<CosmicStorageIdentity>> CaptureStorageIdentityAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var observed = await Store.ReadObservedAsync(IdentityKey, cancellationToken);
                if (observed == null)
                {
                    try { await Store.CreateOnlyAsync(IdentityKey, Guid.NewGuid().ToString("D"), cancellationToken); }
                    catch (StorageLifecycleConflictException) { } // Another caller named the store first; its name is read below.
                }
                var (identity, _) = await ReadIdentityAsync(cancellationToken);
                return new OASISResult<CosmicStorageIdentity>(identity) { IsLoaded = true };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception cause) { return Error<CosmicStorageIdentity>("COSMIC_STORAGE_IDENTITY_UNAVAILABLE", "The store identity could not be read.", cause); }
        }

        /// <summary>Reads only: a missing identity is a failure, never initialized here.</summary>
        internal async Task<(CosmicStorageIdentity Identity, KeyValueObservation Observation)> ReadIdentityAsync(CancellationToken token)
        {
            var observed = await Store.ReadObservedAsync(IdentityKey, token);
            if (observed == null || !Guid.TryParseExact(observed.Value, "D", out var storeId) || storeId == Guid.Empty)
                throw new System.IO.InvalidDataException("The durable store identity is missing or invalid.");
            var endpoint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                "key-value-store-v1:" + StorageType + ":" + StorageEndpoint + ":" + KeyPrefix)));
            return (new CosmicStorageIdentity(StorageType, endpoint, storeId), observed);
        }

        #endregion

        #region Conditional writes

        public OASISResult<IEnumerable<IHolon>> ExecuteConditionalHolonWrite(ConditionalHolonWriteRequest request)
            => ExecuteConditionalHolonWriteAsync(request).GetAwaiter().GetResult();

        public Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonWriteAsync(ConditionalHolonWriteRequest request,
            CancellationToken cancellationToken = default)
            => ExecuteWriteAsync(request, null, cancellationToken);

        private async Task<OASISResult<IEnumerable<IHolon>>> ExecuteWriteAsync(ConditionalHolonWriteRequest request,
            HolonReplicationEnrollment enrollment, CancellationToken cancellationToken)
        {
            // Every enrolled write moves the one queue index, so unrelated writes can reject each other's commit.
            for (var attempt = 1; ; attempt++)
            {
            var committing = false;
            var queued = false;
            string queueRevision = null;
            try
            {
                if (request == null) return Error("COSMIC_CONDITIONAL_WRITE_FAILED", "A conditional request is required.");
                if (request.Write.Authority != StorageType)
                    return Error("COSMIC_AUTHORITY_MISMATCH", "The conditional request belongs to another provider authority.");
                var embedded = request.Write.ReplicationEnrollment;
                if (enrollment != null && embedded != null && Differs(enrollment, embedded))
                    return Error("COSMIC_REPLICATION_ENROLLMENT_MISMATCH", "The explicit and embedded replication enrollments differ.");
                var enrolled = enrollment ?? embedded;
                if (request.Write.ConcreteTypes != null)
                    return Error("COSMIC_CONCRETE_TYPES_UNSUPPORTED", "This store has no concrete type layout.");
                if (request.Operation != ConditionalHolonOperation.Save && request.Write.Conditions.Any(condition => !condition.ExpectedRevisionId.HasValue))
                    return Error("COSMIC_DELETE_REQUIRES_REVISION", "Conditional deletion requires an existing revision for every selected record.");
                var plan = ConditionalHolonPlan.Create(request, StorageType);
                var changes = new Dictionary<string, KeyValueChange>(StringComparer.Ordinal);
                var intent = plan.Fingerprint;
                if (enrolled != null)
                {
                    var durability = await Store.ReadDurabilityAsync(cancellationToken);
                    if (!durability.IsLasting)
                        return Error("COSMIC_REPLICATION_SOURCE_NOT_LASTING",
                            "A store that can lose its queue cannot enroll a write for delivery: " + durability.Reason);
                    if (enrolled.SourceStorageIdentity != null)
                    {
                        var (actual, identity) = await ReadIdentityAsync(cancellationToken);
                        if (actual.BindingFingerprint != enrolled.SourceStorageIdentity.BindingFingerprint)
                            return Error("COSMIC_SOURCE_STORAGE_BINDING_MISMATCH", "The native source does not match the enrolled storage identity.");
                        changes.Add(IdentityKey, KeyValueChange.Unchanged(IdentityKey, identity.Revision));
                    }
                    intent = HolonReplicationFingerprint.Create(plan.Fingerprint, enrolled);
                }
                if (await ReplayAsync(plan, cancellationToken, intent) is { } replay) return replay;

                var current = new Dictionary<Guid, (IHolon Record, KeyValueObservation Observation)>();
                var conflicts = new List<CosmicConcurrencyConflict>();
                foreach (var node in plan.Nodes)
                {
                    var id = node.Snapshot.Id;
                    var found = await ObserveRecordAsync(id, cancellationToken);
                    current.Add(id, found);
                    var expected = plan.ExpectedRevisions[id];
                    var actual = found.Record == null ? (Guid?)null : Revision(found.Record) ?? Guid.Empty;
                    if (expected != actual)
                        conflicts.Add(new CosmicConcurrencyConflict { HolonId = id, ExpectedRevisionId = expected, ActualRevisionId = actual,
                            ActualVersionId = found.Record?.VersionId, ActualVersion = found.Record?.Version });
                }
                if (conflicts.Count != 0)
                    return Error(CosmicConcurrencyException.Code, "The persisted revisions changed; reload and resolve the conflict.",
                        new CosmicConcurrencyException(conflicts));

                var now = DateTime.UtcNow;
                var actor = request.Write.ActorId;
                var records = new Dictionary<Guid, IHolon>();
                foreach (var node in plan.Nodes)
                {
                    var id = node.Snapshot.Id;
                    var previous = current[id].Record;
                    var record = Copy(plan.Operation == ConditionalHolonOperation.Save ? (IHolon)node.Snapshot : previous);
                    if (record is Holon holon)
                        holon.ChildRoleManifestJson = request.SubmittedRelationships.TryGetValue(id, out var manifest)
                            ? HolonChildRoleManifestJson.Serialize(manifest) : (previous as Holon)?.ChildRoleManifestJson;
                    record.Version = previous == null ? 1 : checked(previous.Version + 1);
                    record.PreviousVersionId = previous?.VersionId ?? Guid.Empty;
                    record.VersionId = Guid.NewGuid();
                    record.CreatedDate = previous?.CreatedDate ?? now;
                    record.CreatedByAvatarId = previous?.CreatedByAvatarId ?? actor;
                    record.ModifiedDate = previous == null ? DateTime.MinValue : now;
                    record.ModifiedByAvatarId = previous == null ? Guid.Empty : actor;
                    if (plan.Operation != ConditionalHolonOperation.Save)
                    {
                        record.IsActive = false; record.DeletedDate = now; record.DeletedByAvatarId = actor;
                    }
                    else HolonSaveLifecycle.RequireCompatibleSave(previous, record);
                    Localise(record, previous);
                    records.Add(id, record);
                }

                await StageRecordsAsync(changes, plan, current, records, cancellationToken);
                var roots = Link(plan, records);
                var receipt = ConditionalHolonReceipt.Write(roots, plan);
                ConditionalHolonReceipt.Read(receipt, plan);
                StageReceipt(changes, plan, receipt, intent);
                if (enrolled != null)
                {
                    queueRevision = await StageObligationsAsync(changes, request, enrolled, roots, cancellationToken);
                    queued = true;
                }
                cancellationToken.ThrowIfCancellationRequested();
                committing = true;
                await Store.CommitAsync(changes.Values.ToList(), cancellationToken);
                return await AcknowledgeAsync(plan, roots);
            }
            catch (StorageLifecycleConflictException cause) when (committing && queued)
            {
                // Nothing was committed. Only a moved queue index is worth deciding again.
                try
                {
                    var (_, moved) = await KeyValueOutboxDocuments.ReadIndexAsync(Store, KeyPrefix, cancellationToken);
                    if (attempt < KeyValueOutboxDocuments.Attempts && moved?.Revision != queueRevision) continue;
                }
                catch (Exception unreadable) when (!cancellationToken.IsCancellationRequested)
                {
                    return Failure(unreadable, false, "COSMIC_CONDITIONAL_WRITE_FAILED");
                }
                return Failure(cause, committing, "COSMIC_CONDITIONAL_WRITE_FAILED");
            }
            catch (HolonDestinationRebindRequiredException cause)
            {
                return Error(HolonDestinationRebindRequiredException.Code, cause.Message, cause);
            }
            catch (Exception cause) { return Failure(cause, committing, "COSMIC_CONDITIONAL_WRITE_FAILED"); }
            }
        }

        #endregion

        #region Committed replicas

        public OASISResult<IEnumerable<IHolon>> ApplyCommittedHolonReplica(CommittedHolonReplicaRequest request)
            => ApplyCommittedHolonReplicaAsync(request).GetAwaiter().GetResult();

        public Task<OASISResult<IEnumerable<IHolon>>> ApplyCommittedHolonReplicaAsync(CommittedHolonReplicaRequest request,
            CancellationToken cancellationToken = default)
            => ApplyReplicaAsync(request, null, cancellationToken);

        public OASISResult<IEnumerable<IHolon>> ApplyBoundCommittedHolonReplica(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage)
            => ApplyBoundCommittedHolonReplicaAsync(request, expectedStorage).GetAwaiter().GetResult();

        public Task<OASISResult<IEnumerable<IHolon>>> ApplyBoundCommittedHolonReplicaAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(expectedStorage);
            return ApplyReplicaAsync(request, expectedStorage, cancellationToken);
        }

        private sealed class ReplicaHead
        {
            public string SourceId; public ProviderType SourceAuthority; public IHolon Snapshot; public bool HardDeleted;
            public KeyValueObservation Observation;
        }

        private async Task<OASISResult<IEnumerable<IHolon>>> ApplyReplicaAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage, CancellationToken token)
        {
            var committing = false;
            try
            {
                if (request == null) return Error("COSMIC_REPLICA_WRITE_INVALID", "A committed replica request is required.");
                if (request.SourceConcreteTypes != null)
                    return Error("COSMIC_CONCRETE_TYPES_UNSUPPORTED", "This store has no concrete type layout.");
                CommittedHolonReplicaPlan.ValidateNativeDestination(request, expectedStorage);
                var plan = CommittedHolonReplicaPlan.Create(request, StorageType);
                var changes = new Dictionary<string, KeyValueChange>(StringComparer.Ordinal);
                // Binding admission precedes even receipt replay, and the commit holds the identity unchanged.
                if (expectedStorage != null)
                {
                    var (actual, observation) = await ReadIdentityAsync(token);
                    if (actual.BindingFingerprint != expectedStorage.BindingFingerprint)
                        return Error("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH", "The native receiver does not match the enrolled storage identity.");
                    changes.Add(IdentityKey, KeyValueChange.Unchanged(IdentityKey, observation.Revision));
                }
                if (await ReplayAsync(plan, token) is { } replay) return replay;

                var current = new Dictionary<Guid, (IHolon Record, KeyValueObservation Observation)>();
                var heads = new Dictionary<Guid, ReplicaHead>();
                var held = new Dictionary<Guid, IHolon>();
                var conflicts = new List<Guid>();
                foreach (var node in plan.Nodes)
                {
                    var model = node.Snapshot;
                    var found = await ObserveRecordAsync(model.Id, token);
                    var head = await ReadHeadAsync(model.Id, token);
                    current.Add(model.Id, found); heads.Add(model.Id, head);
                    var local = found.Record;
                    // A change made on a copy is accepted when it was based on exactly the version held here now.
                    var basedOnCurrent = local != null && local.VersionId != Guid.Empty
                        && model.PreviousVersionId == local.VersionId && model.Version - 1 == local.Version;
                    if (head == null)
                    {
                        if (!basedOnCurrent && (local != null || model.Version != 1 || model.PreviousVersionId != Guid.Empty))
                            conflicts.Add(model.Id);
                        continue;
                    }
                    var stored = head.Snapshot;
                    var revision = Revision(stored).Value;
                    if (plan.Operation != ConditionalHolonOperation.HardDelete && !head.HardDeleted
                        && head.SourceId == plan.SourceId && head.SourceAuthority == plan.SourceAuthority
                        && local != null && local.VersionId == model.VersionId && local.Version == model.Version
                        && stored.VersionId == model.VersionId && stored.Version == model.Version && Revision(local) == revision)
                        held.Add(stored.Id, stored);
                    // The same version under a different revision was rewritten here without a new version: never taken over.
                    if (basedOnCurrent && !(local.VersionId == stored.VersionId && Revision(local) != revision)) continue;
                    if (head.SourceId != plan.SourceId || head.SourceAuthority != plan.SourceAuthority
                        || model.PreviousVersionId != stored.VersionId || model.Version - 1 != stored.Version
                        || (head.HardDeleted ? local != null : local == null || local.VersionId != stored.VersionId
                            || local.Version != stored.Version || Revision(local) != revision))
                        conflicts.Add(model.Id);
                }
                // Already held in full: acknowledged, and nothing is written.
                if (held.Count == plan.Nodes.Count && plan.AcknowledgeHeld(held) is { } acknowledged)
                    return ConditionalHolonAcknowledgement.Create(acknowledged, plan.Operation);
                if (conflicts.Count != 0)
                    return Error("COSMIC_REPLICA_LINEAGE_CONFLICT",
                        "Replica source lineage, local revision or enrollment differs for: " + string.Join(",", conflicts));

                var records = new Dictionary<Guid, IHolon>();
                foreach (var node in plan.Nodes)
                {
                    var id = node.Snapshot.Id;
                    var record = Copy(node.Snapshot);
                    Localise(record, current[id].Record ?? heads[id]?.Snapshot);
                    records.Add(id, record);
                }
                await StageRecordsAsync(changes, plan, current, records, token);
                foreach (var pair in records)
                {
                    var key = HeadKey(pair.Key);
                    var json = new JObject
                    {
                        ["source"] = plan.SourceId, ["authority"] = plan.SourceAuthority.ToString(),
                        ["record"] = OasisJson.Serialize(pair.Value), ["hardDeleted"] = plan.Operation == ConditionalHolonOperation.HardDelete
                    }.ToString(Newtonsoft.Json.Formatting.None);
                    changes.Add(key, heads[pair.Key] == null ? KeyValueChange.Create(key, json)
                        : KeyValueChange.Replace(key, json, heads[pair.Key].Observation.Revision));
                }
                var roots = Link(plan, records);
                var receipt = ConditionalHolonReceipt.Write(roots, plan);
                ConditionalHolonReceipt.Read(receipt, plan);
                StageReceipt(changes, plan, receipt);
                token.ThrowIfCancellationRequested();
                committing = true;
                await Store.CommitAsync(changes.Values.ToList(), token);
                return await AcknowledgeAsync(plan, roots);
            }
            catch (Exception cause) { return Failure(cause, committing, "COSMIC_REPLICA_WRITE_FAILED"); }
        }

        private async Task<ReplicaHead> ReadHeadAsync(Guid id, CancellationToken token)
        {
            var observed = await Store.ReadObservedAsync(HeadKey(id), token);
            if (observed == null) return null;
            var document = OasisJson.ParseStoredObject(observed.Value);
            var record = OasisJson.DeserializeStored<IHolon>(document.Value<string>("record"));
            if (record == null || record.Id != id || record.Version < 1 || record.VersionId == Guid.Empty
                || (Revision(record) ?? Guid.Empty) == Guid.Empty || document["hardDeleted"]?.Type != JTokenType.Boolean
                || !Enum.TryParse<ProviderType>(document.Value<string>("authority"), out var authority))
                throw new System.IO.InvalidDataException("Committed replica head snapshot/revision is inconsistent.");
            return new ReplicaHead { SourceId = document.Value<string>("source"), SourceAuthority = authority, Snapshot = record,
                HardDeleted = document.Value<bool>("hardDeleted"), Observation = observed };
        }

        public async Task<OASISResult<CommittedHolonReplicaReceiptEvidence>> ReadCommittedHolonReplicaReceiptAsync(
            CommittedHolonReplicaReceiptReadRequest request, CancellationToken cancellationToken = default)
        {
            try
            {
                if (request == null || request.ExpectedStorage.Authority != StorageType)
                    return Error<CommittedHolonReplicaReceiptEvidence>("COSMIC_REPLICA_RECEIPT_OPTIONS_INVALID", "An exact receipt intent and binding are required.");
                var (actual, _) = await ReadIdentityAsync(cancellationToken);
                if (actual.BindingFingerprint != request.ExpectedStorage.BindingFingerprint)
                    return Error<CommittedHolonReplicaReceiptEvidence>("COSMIC_REPLICA_RECEIPT_STORAGE_MISMATCH", "The physical receiver differs from the reviewed binding.");
                var plan = CommittedHolonReplicaReceiptProjection.Prepare(request);
                var stored = await ReadReceiptAsync(plan.OperationId, cancellationToken);
                // One key holds the whole receipt, so a single read of it is a consistent observation.
                var evidence = CommittedHolonReplicaReceiptProjection.Project(request, plan, stored.Fingerprint,
                    stored.Acknowledgement, HolonReplicaHeadReadConsistency.NativeSnapshot);
                return new OASISResult<CommittedHolonReplicaReceiptEvidence>(evidence) { IsLoaded = true };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception cause)
            {
                return Error<CommittedHolonReplicaReceiptEvidence>("COSMIC_REPLICA_RECEIPT_UNVERIFIED",
                    "Historical delivery could not be verified; no mutation was attempted.", cause);
            }
        }

        #endregion

        #region Shared parts of a commit

        private async Task<(IHolon Record, KeyValueObservation Observation)> ObserveRecordAsync(Guid id, CancellationToken token)
        {
            var observed = await Store.ReadObservedAsync(HolonKey(id), token);
            if (observed == null) return (null, null);
            var record = OasisJson.DeserializeStored<IHolon>(observed.Value);
            if (record == null || record.Id != id) throw new System.IO.InvalidDataException("Stored record ID does not match its storage key.");
            return (record, observed);
        }

        private Guid? Revision(IHolon record) => CosmicConcurrency.GetProviderRevisionId(record, StorageType);

        private static IHolon Copy(IHolon record) => OasisJson.Deserialize<IHolon>(OasisJson.Serialize(record));

        /// <summary>Gives a record this store's own key and a new revision, keeping what else this store noted about it.</summary>
        private void Localise(IHolon record, IHolon previous)
        {
            record.ProviderMetaData ??= new Dictionary<ProviderType, Dictionary<string, string>>();
            record.ProviderMetaData[StorageType] = previous?.ProviderMetaData != null
                && previous.ProviderMetaData.TryGetValue(StorageType, out var local) && local != null
                ? new Dictionary<string, string>(local) : new Dictionary<string, string>();
            StampProviderRevision(record);
            record.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
            record.ProviderUniqueStorageKey[StorageType] = record.Id.ToString();
            record.IsNewHolon = false;
        }

        private async Task StageRecordsAsync(Dictionary<string, KeyValueChange> changes, IAtomicHolonWritePlan plan,
            Dictionary<Guid, (IHolon Record, KeyValueObservation Observation)> current, Dictionary<Guid, IHolon> records,
            CancellationToken token)
        {
            foreach (var pair in records)
            {
                var id = pair.Key; var record = pair.Value;
                var (previous, observed) = current[id];
                var key = HolonKey(id);
                var oldParentKey = previous == null || previous.ParentHolonId == Guid.Empty ? null : ParentKey(previous.ParentHolonId, id);
                if (plan.Operation == ConditionalHolonOperation.HardDelete)
                {
                    changes.Add(key, observed == null ? KeyValueChange.StillAbsent(key) : KeyValueChange.Delete(key, observed.Revision));
                    if (oldParentKey != null) await StageDeleteAsync(changes, oldParentKey, token);
                    foreach (var childLink in await Backend.ListKeysAsync(ParentPrefix(id), token))
                        await StageDeleteAsync(changes, childLink, token);
                    foreach (var version in await ObserveHistoricalDeletesAsync<IHolon>(key, id, Store))
                        changes.TryAdd(version.Key, KeyValueChange.Delete(version.Key, version.Observation.Revision));
                    continue;
                }
                var json = OasisJson.Serialize(record);
                changes.Add(key, observed == null ? KeyValueChange.Create(key, json) : KeyValueChange.Replace(key, json, observed.Revision));
                if (previous != null && IsVersionControlEnabled)
                {
                    var historyKey = VersionKey(key, previous.Version);
                    var history = OasisJson.Serialize(previous);
                    var archived = await Store.ReadObservedAsync(historyKey, token);
                    if (archived != null && !string.Equals(archived.Value, history, StringComparison.Ordinal))
                        throw new System.IO.InvalidDataException("Immutable record history differs from the observed canonical record.");
                    changes.Add(historyKey, archived == null ? KeyValueChange.Create(historyKey, history)
                        : KeyValueChange.Unchanged(historyKey, archived.Revision));
                }
                var nextParentKey = record.ParentHolonId == Guid.Empty ? null : ParentKey(record.ParentHolonId, id);
                if (nextParentKey != null) changes[nextParentKey] = KeyValueChange.Put(nextParentKey, id.ToString());
                if (oldParentKey != null && oldParentKey != nextParentKey) await StageDeleteAsync(changes, oldParentKey, token);
            }
        }

        private async Task StageDeleteAsync(Dictionary<string, KeyValueChange> changes, string key, CancellationToken token)
        {
            var observed = await Store.ReadObservedAsync(key, token);
            if (observed != null) changes.TryAdd(key, KeyValueChange.Delete(key, observed.Revision));
        }

        private static List<IHolon> Link(IAtomicHolonWritePlan plan, Dictionary<Guid, IHolon> records)
        {
            foreach (var pair in records) pair.Value.Children = plan.ChildIds[pair.Key].Select(id => records[id]).ToList();
            return plan.RootIds.Select(id => records[id]).ToList();
        }

        private void StageReceipt(Dictionary<string, KeyValueChange> changes, IAtomicHolonWritePlan plan, string acknowledgement,
            string intent = null)
        {
            var key = ReceiptKey(plan.OperationId);
            changes.Add(key, KeyValueChange.Create(key,
                new JObject { ["intent"] = intent ?? plan.Fingerprint, ["result"] = acknowledgement }.ToString(Newtonsoft.Json.Formatting.None)));
        }

        private async Task<(string Fingerprint, string Acknowledgement)> ReadReceiptAsync(Guid operationId, CancellationToken token)
        {
            var observed = await Store.ReadObservedAsync(ReceiptKey(operationId), token);
            if (observed == null) return (null, null);
            var document = OasisJson.ParseStoredObject(observed.Value);
            var fingerprint = document.Value<string>("intent");
            var acknowledgement = document.Value<string>("result");
            if (fingerprint == null || acknowledgement == null) throw new System.IO.InvalidDataException("Stored receipt is incomplete.");
            return (fingerprint, acknowledgement);
        }

        /// <summary>The stored acknowledgement of this operation, never re-read from today's records; null when there is none.</summary>
        private async Task<OASISResult<IEnumerable<IHolon>>> ReplayAsync(IAtomicHolonWritePlan plan, CancellationToken token, string intent = null)
        {
            var stored = await ReadReceiptAsync(plan.OperationId, token);
            if (stored.Fingerprint == null) return null;
            if (stored.Fingerprint != (intent ?? plan.Fingerprint))
                return Error("COSMIC_OPERATION_ID_REUSED", "This operation is bound to different write content or actor.");
            return ConditionalHolonAcknowledgement.Create(ConditionalHolonReceipt.Read(stored.Acknowledgement, plan), plan.Operation);
        }

        /// <summary>The commit is done; a search copy that cannot follow is reported without denying the write.</summary>
        private async Task<OASISResult<IEnumerable<IHolon>>> AcknowledgeAsync(IAtomicHolonWritePlan plan, List<IHolon> roots)
        {
            var result = ConditionalHolonAcknowledgement.Create(roots, plan.Operation);
            try
            {
                foreach (var node in HolonGraphWritePlan.Create(roots, true, true, 0, 0).Nodes)
                    await SyncSearchMirrorAsync(node.Source, plan.Operation == ConditionalHolonOperation.HardDelete);
            }
            catch (Exception cause)
            {
                result.IsWarning = true; result.WarningCount++; result.Exception = cause;
                result.Message = "The write is committed, but the search copy was not updated.";
            }
            return result;
        }

        private OASISResult<IEnumerable<IHolon>> Failure(Exception cause, bool committing, string code)
        {
            if (cause is StorageLifecycleConflictException)
                return Error(committing ? "COSMIC_CONCURRENT_WRITE" : StorageLifecycleConflictException.ErrorCode,
                    "The atomic write did not commit.", cause);
            if (committing && NativeMutationReconciliation.IsRequired(cause))
                return Error("COSMIC_WRITE_RECONCILIATION_REQUIRED", "Reconcile the original operation receipt before another mutation.", cause);
            return Error(code, "The atomic write did not commit.", cause);
        }

        private OASISResult<IEnumerable<IHolon>> Error(string code, string message, Exception cause = null)
            => Error<IEnumerable<IHolon>>(code, message, cause);

        private OASISResult<T> Error<T>(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = $"{Name}: {message}", Exception = cause };

        #endregion
    }
}

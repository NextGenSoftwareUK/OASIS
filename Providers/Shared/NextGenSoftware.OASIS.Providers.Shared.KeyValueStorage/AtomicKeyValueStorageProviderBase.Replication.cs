using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>The sending side: a write and its delivery obligations are one commit.</summary>
    public abstract partial class AtomicKeyValueStorageProviderBase : IBoundAtomicHolonReplicationStorageProvider,
        IBoundHolonReplicationOutboxSource
    {
        internal IAtomicKeyValueBackend AtomicStore => Store;
        internal string OutboxKeyPrefix => KeyPrefix;
        internal ProviderType OutboxAuthority => StorageType;
        internal string OutboxIdentityKey => IdentityKey;

        public OASISResult<IEnumerable<IHolon>> ExecuteReplicatingHolonWrite(ConditionalHolonWriteRequest request,
            HolonReplicationEnrollment enrollment)
            => ExecuteReplicatingHolonWriteAsync(request, enrollment).GetAwaiter().GetResult();

        public Task<OASISResult<IEnumerable<IHolon>>> ExecuteReplicatingHolonWriteAsync(ConditionalHolonWriteRequest request,
            HolonReplicationEnrollment enrollment, CancellationToken cancellationToken = default)
            => enrollment == null
                ? Task.FromResult(Error("COSMIC_REPLICATION_ENROLLMENT_REQUIRED", "Atomic replication requires explicit source and target enrollment."))
                : ExecuteWriteAsync(request, enrollment, cancellationToken);

        public OASISResult<IHolonReplicationReadinessOutbox> GetHolonReplicationOutbox()
        {
            try
            {
                _ = Store;
                return new OASISResult<IHolonReplicationReadinessOutbox>(new KeyValueHolonReplicationOutbox(this));
            }
            catch (NotSupportedException cause)
            {
                return Error<IHolonReplicationReadinessOutbox>("COSMIC_OUTBOX_SOURCE_UNAVAILABLE", cause.Message, cause);
            }
        }

        public OASISResult<IHolonReplicationRouteInventoryOutbox> GetBoundHolonReplicationOutbox(CosmicStorageIdentity expectedSource)
        {
            if (expectedSource == null || expectedSource.Authority != StorageType)
                return Error<IHolonReplicationRouteInventoryOutbox>("COSMIC_OUTBOX_SOURCE_STORAGE_BINDING_INVALID",
                    "The expected outbox source belongs to another provider authority.");
            try
            {
                _ = Store;
                return new OASISResult<IHolonReplicationRouteInventoryOutbox>(
                    new KeyValueHolonReplicationOutbox(this, null, expectedSource));
            }
            catch (NotSupportedException cause)
            {
                return Error<IHolonReplicationRouteInventoryOutbox>("COSMIC_OUTBOX_SOURCE_UNAVAILABLE", cause.Message, cause);
            }
        }

        private string DestinationKey(CosmicStorageIdentity source, ProviderType target)
            => $"{KeyPrefix}outbox/destination/{source.BindingFingerprint}/{target}";

        /// <summary>Adds one obligation per target, and the destinations first approved by this write, to the write's commit.
        /// Returns the index revision the obligations were numbered from.</summary>
        private async Task<string> StageObligationsAsync(Dictionary<string, KeyValueChange> changes, ConditionalHolonWriteRequest request,
            HolonReplicationEnrollment enrollment, List<IHolon> committed, CancellationToken token)
        {
            foreach (var route in enrollment.NativeRoutes)
            {
                var key = DestinationKey(route.SourceStorage, route.TargetStorage.Authority);
                var observed = await Store.ReadObservedAsync(key, token);
                if (observed != null)
                {
                    var known = ReadDestination(observed.Value, route.SourceStorage, route.TargetStorage.Authority);
                    if (known.Route.TargetStorage.BindingFingerprint != route.TargetStorage.BindingFingerprint)
                        throw new HolonDestinationRebindRequiredException();
                    changes.TryAdd(key, KeyValueChange.Unchanged(key, observed.Revision));
                    continue;
                }
                var operation = request.Write.OperationId;
                var json = HolonDestinationBindingRecord.Capture(new HolonReplicationDestinationBinding(route, operation, operation));
                changes.TryAdd(key, KeyValueChange.Create(key, KeyValueOutboxDocuments.Write(
                    new[] { json, HolonDestinationBindingRecord.Digest(json) })));
            }

            var payload = CommittedHolonReplicaPayload.Capture(new CommittedHolonReplicaRequest(request.Write.OperationId,
                enrollment.SourceId, StorageType, request.Write.ActorId, request.Operation, committed,
                request.SaveChildren, request.Recursive, request.MaxChildDepth,
                enrollment.NativeRoutes.Count == 0 ? null : enrollment.NativeRoutes, null));
            var digest = KeyValueOutboxDocuments.PayloadDigest(payload);
            var (index, observation) = await KeyValueOutboxDocuments.ReadIndexAsync(Store, KeyPrefix, token);
            foreach (var target in enrollment.TargetIds)
            {
                var sequence = index.Next; index.Next = checked(sequence + 1);
                if (!index.Targets.TryGetValue(target, out var queued)) index.Targets.Add(target, queued = new List<long>());
                queued.Add(sequence);
                var key = KeyValueOutboxDocuments.EntryKey(KeyPrefix, sequence);
                changes.Add(key, KeyValueChange.Create(key, KeyValueOutboxDocuments.Write(new KeyValueOutboxEntry
                {
                    Sequence = sequence, Operation = request.Write.OperationId, Target = target, Source = enrollment.SourceId,
                    Authority = StorageType.ToString(), Actor = request.Write.ActorId, Payload = payload, Digest = digest,
                    State = HolonDeliveryState.Pending.ToString()
                })));
            }
            var indexKey = KeyValueOutboxDocuments.IndexKey(KeyPrefix);
            var document = KeyValueOutboxDocuments.Write(index);
            changes.Add(indexKey, observation == null ? KeyValueChange.Create(indexKey, document)
                : KeyValueChange.Replace(indexKey, document, observation.Revision));
            return observation?.Revision;
        }

        private static HolonReplicationDestinationBinding ReadDestination(string stored, CosmicStorageIdentity source,
            ProviderType target)
        {
            string[] parts;
            try { parts = Newtonsoft.Json.JsonConvert.DeserializeObject<string[]>(stored); }
            catch (Newtonsoft.Json.JsonException cause) { throw new InvalidDataException("Invalid destination binding record.", cause); }
            if (parts == null || parts.Length != 2) throw new InvalidDataException("Invalid destination binding record.");
            return HolonDestinationBindingRecord.Read(parts[0], parts[1], source, target);
        }

        private static bool Differs(HolonReplicationEnrollment first, HolonReplicationEnrollment second)
            => first.SourceId != second.SourceId || !first.TargetIds.SequenceEqual(second.TargetIds)
                || first.SourceStorageIdentity?.BindingFingerprint != second.SourceStorageIdentity?.BindingFingerprint
                || first.NativeRoutes.Count != second.NativeRoutes.Count;
    }
}

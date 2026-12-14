using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;
using Raven.Client.Exceptions;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS;

public partial class RavenDBOASIS : IBoundCommittedHolonReplicaStorageProvider, ICommittedHolonReplicaReceiptStorageProvider
{
    private const ProviderType ReplicaAuthority = Core.Enums.ProviderType.RavenDBOASIS;
    private const string ReplicaBindingId = "OasisReplicaBindings/store";

    private sealed class ReplicaJournalDoc
    {
        public string Fingerprint { get; set; } = "";
        public Guid WriteFence { get; set; }
        public string RequestHash { get; set; } = "";
        public string ResultJson { get; set; } = "";
    }

    private sealed class ReplicaHeadDoc
    {
        public string SourceId { get; set; } = "";
        public string SourceAuthority { get; set; } = "";
        public string SnapshotJson { get; set; } = "";
        public string SnapshotDigest { get; set; } = "";
        public string RevisionId { get; set; } = "";
        public bool HardDeleted { get; set; }
    }

    public OASISResult<IEnumerable<IHolon>> ApplyCommittedHolonReplica(CommittedHolonReplicaRequest request)
        => ApplyCommittedHolonReplicaAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<IEnumerable<IHolon>>> ApplyCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CancellationToken cancellationToken = default)
        => ApplyRavenReplicaAsync(request, null, cancellationToken);

    public OASISResult<IEnumerable<IHolon>> ApplyBoundCommittedHolonReplica(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage)
        => ApplyBoundCommittedHolonReplicaAsync(request, expectedStorage).GetAwaiter().GetResult();

    public Task<OASISResult<IEnumerable<IHolon>>> ApplyBoundCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
        => ApplyRavenReplicaAsync(request, expectedStorage ?? throw new ArgumentNullException(nameof(expectedStorage)), cancellationToken);

    private async Task<OASISResult<IEnumerable<IHolon>>> ApplyRavenReplicaAsync(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity? expectedStorage, CancellationToken token)
    {
        var commitEntered = false;
        try
        {
            token.ThrowIfCancellationRequested();
            CommittedHolonReplicaPlan.ValidateNativeDestination(request, expectedStorage);
            var plan = CommittedHolonReplicaPlan.Create(request, ReplicaAuthority);
            if (!IsProviderActivated || ProviderType.Value != ReplicaAuthority)
                throw new InvalidOperationException("Activate RavenDB before applying a replica.");

            // Unbound callers still provision an identity before committing. Bound callers must already be enrolled.
            if (expectedStorage == null)
            {
                var captured = await CaptureStorageIdentityAsync(token).ConfigureAwait(false);
                if (captured.IsError || captured.Result == null)
                    throw new InvalidDataException("RavenDB replica identity is unavailable.", captured.Exception);
                expectedStorage = captured.Result;
            }
            var identity = await ReadReplicaStorageIdentityAsync(token).ConfigureAwait(false);
            if (identity.BindingFingerprint != expectedStorage.BindingFingerprint)
                return ReplicaFailure("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH", "RavenDB differs from the enrolled replica store.");

            using var session = GetStore().OpenAsyncSession();
            session.Advanced.UseOptimisticConcurrency = true;
            var binding = await session.LoadAsync<ReplicaJournalDoc>(ReplicaBindingId, token).ConfigureAwait(false);
            if (binding?.Fingerprint != identity.BindingFingerprint)
                return ReplicaFailure("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH", "RavenDB no longer has the enrolled replica binding.");

            var receiptId = $"OasisReplicaReceipts/{plan.OperationId:D}";
            var receipt = await session.LoadAsync<ReplicaJournalDoc>(receiptId, token).ConfigureAwait(false);
            if (receipt != null)
            {
                if (receipt.RequestHash != plan.Fingerprint)
                    return ReplicaFailure("COSMIC_REPLICA_ACKNOWLEDGEMENT_INVALID", "The RavenDB receipt belongs to another request.");
                return ConditionalHolonAcknowledgement.Create(ConditionalHolonReceipt.Read(receipt.ResultJson, plan), plan.Operation);
            }

            var documents = await session.LoadAsync<HolonDoc>(
                plan.Nodes.Select(node => $"OasisHolons/{node.Snapshot.Id:D}"), token).ConfigureAwait(false);
            var heads = await session.LoadAsync<ReplicaHeadDoc>(
                plan.Nodes.Select(node => $"OasisReplicaHeads/{node.Snapshot.Id:D}"), token).ConfigureAwait(false);
            var records = new Dictionary<Guid, IHolon>();
            var hardDelete = plan.Operation == ConditionalHolonOperation.HardDelete;

            foreach (var node in plan.Nodes)
            {
                var row = node.Snapshot;
                var documentId = $"OasisHolons/{row.Id:D}";
                var headId = $"OasisReplicaHeads/{row.Id:D}";
                var document = documents[documentId];
                var current = ReadReplicaHolon(document, row.Id);
                var head = heads[headId];
                if (head != null)
                {
                    var evidence = HolonReplicaHeadRecord.Read(row.Id, ReplicaAuthority, head.SourceId,
                        head.SourceAuthority, head.SnapshotJson, head.SnapshotDigest, head.RevisionId, head.HardDeleted).Evidence;
                    HolonReplicaHeadRecord.ValidateCurrent(row.Id, ReplicaAuthority, current, evidence);
                    if (evidence.SourceId != plan.SourceId || evidence.SourceAuthority != plan.SourceAuthority ||
                        evidence.VersionId != row.PreviousVersionId || evidence.Version != row.Version - 1)
                        return ReplicaFailure("COSMIC_REPLICA_LINEAGE_CONFLICT", "RavenDB replica lineage differs from the committed source.");
                }
                else if (current != null || row.Version != 1)
                    return ReplicaFailure("COSMIC_REPLICA_LINEAGE_CONFLICT", "RavenDB requires an initial source revision.");

                row.ProviderUniqueStorageKey ??= new();
                row.ProviderUniqueStorageKey[ReplicaAuthority] = row.Id.ToString("D");
                row.PreviousVersionProviderUniqueStorageKey?.Remove(ReplicaAuthority);
                row.ProviderMetaData?.Remove(ReplicaAuthority);
                CosmicConcurrency.SetProviderRevisionId(row, ReplicaAuthority, Guid.NewGuid());
                row.InstanceSavedOnProviderType = new EnumValue<ProviderType>(ReplicaAuthority);
                var json = StoredRecordJson.Serialize<IHolon>(row);
                var stored = ReadStoredHolon(json) ?? throw new InvalidDataException("RavenDB replica could not be decoded.");
                plan.ValidateAcknowledgedRecord(stored);

                if (hardDelete)
                {
                    if (document != null) session.Delete(document);
                }
                else
                {
                    var next = document ?? new HolonDoc { Id = documentId };
                    next.ParentHolonId = stored.ParentHolonId.ToString("D");
                    next.HolonType = (int)stored.HolonType;
                    next.IsDeleted = stored.IsDeleted;
                    next.DataJson = json;
                    next.CqlName = stored.Name;
                    next.CqlDescription = stored.Description;
                    next.CqlContentVersion = RavenDbCqlCompiler.ContentVersion;
                    if (document == null)
                        await session.StoreAsync(next, string.Empty, documentId, token).ConfigureAwait(false);
                }

                var nextHead = head ?? new ReplicaHeadDoc();
                nextHead.SourceId = plan.SourceId;
                nextHead.SourceAuthority = plan.SourceAuthority.ToString();
                nextHead.SnapshotJson = StoredRecordJson.Serialize<IHolon>(stored);
                nextHead.SnapshotDigest = HolonRecoveryEvidenceJson.Digest(nextHead.SnapshotJson);
                nextHead.RevisionId = CosmicConcurrency.GetProviderRevisionId(stored, ReplicaAuthority)!.Value.ToString("D");
                nextHead.HardDeleted = hardDelete;
                if (head == null) await session.StoreAsync(nextHead, string.Empty, headId, token).ConfigureAwait(false);
                records.Add(stored.Id, stored);
            }

            foreach (var edge in plan.ChildIds)
                records[edge.Key].Children = edge.Value.Select(id => records[id]).ToList();
            var receiptJson = ConditionalHolonReceipt.Write(plan.RootIds.Select(id => records[id]).ToArray(), plan);
            var acknowledged = ConditionalHolonReceipt.Read(receiptJson, plan);
            await session.StoreAsync(new ReplicaJournalDoc { RequestHash = plan.Fingerprint, ResultJson = receiptJson },
                string.Empty, receiptId, token).ConfigureAwait(false);

            // The optimistic batch includes the binding document to fence concurrent changes or replacement.
            binding.WriteFence = Guid.NewGuid();
            token.ThrowIfCancellationRequested();
            commitEntered = true;
            await session.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            return ConditionalHolonAcknowledgement.Create(acknowledged, plan.Operation);
        }
        catch (ConcurrencyException cause)
        {
            return ReplicaFailure("COSMIC_REPLICA_WRITE_FAILED", "A concurrent RavenDB change prevented the replica transaction.", cause);
        }
        catch (Exception cause)
        {
            if (!commitEntered) token.ThrowIfCancellationRequested();
            return ReplicaFailure(commitEntered ? "COSMIC_CONDITIONAL_RECONCILIATION_REQUIRED" : "COSMIC_REPLICA_WRITE_FAILED",
                "RavenDB replica apply failed.", commitEntered
                    ? new RavenReplicaReconciliationException(request?.OperationId ?? Guid.Empty, cause) : cause);
        }
    }

    public async Task<OASISResult<CommittedHolonReplicaReceiptEvidence>> ReadCommittedHolonReplicaReceiptAsync(
        CommittedHolonReplicaReceiptReadRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request == null || ProviderType.Value != ReplicaAuthority || request.ExpectedStorage.Authority != ReplicaAuthority)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_OPTIONS_INVALID",
                Message = "An exact RavenDB replica receipt intent and binding are required." };
        try
        {
            if (!IsProviderActivated) throw new InvalidOperationException("Activate RavenDB before reading replica receipts.");
            var plan = CommittedHolonReplicaReceiptProjection.Prepare(request);
            var identity = await ReadReplicaStorageIdentityAsync(cancellationToken).ConfigureAwait(false);
            using var session = GetStore().OpenAsyncSession();
            var receiptId = $"OasisReplicaReceipts/{plan.OperationId:D}";
            var documents = await session.LoadAsync<ReplicaJournalDoc>(new[] { ReplicaBindingId, receiptId }, cancellationToken)
                .ConfigureAwait(false);
            if (identity.BindingFingerprint != request.ExpectedStorage.BindingFingerprint ||
                documents[ReplicaBindingId]?.Fingerprint != identity.BindingFingerprint)
                return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_STORAGE_MISMATCH",
                    Message = "RavenDB differs from the reviewed replica store." };
            var receipt = documents[receiptId];
            var evidence = CommittedHolonReplicaReceiptProjection.Project(request, plan, receipt?.RequestHash, receipt?.ResultJson,
                HolonReplicaHeadReadConsistency.NativeSnapshot);
            return new(evidence) { IsLoaded = true };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_UNVERIFIED",
                Exception = cause, Message = "The RavenDB replica receipt could not be verified." };
        }
    }

    private static Holon? ReadReplicaHolon(HolonDoc? document, Guid id)
    {
        if (document == null) return null;
        var row = ReadStoredHolon(document.DataJson);
        if (row == null || row.Id != id || row.ParentHolonId.ToString("D") != document.ParentHolonId ||
            (int)row.HolonType != document.HolonType || row.IsDeleted != document.IsDeleted)
            throw new InvalidDataException("RavenDB replica fields differ from the stored record.");
        return row;
    }

    private static OASISResult<IEnumerable<IHolon>> ReplicaFailure(string code, string message, Exception? cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

    private sealed class RavenReplicaReconciliationException(Guid operationId, Exception cause)
        : Exception("RavenDB replica commit requires reconciliation against the original receipt.", cause),
            INativeMutationReconciliationRequired
    {
        public Guid OperationId { get; } = operationId;
        public string OriginalTransactionId => string.Empty;
    }
}

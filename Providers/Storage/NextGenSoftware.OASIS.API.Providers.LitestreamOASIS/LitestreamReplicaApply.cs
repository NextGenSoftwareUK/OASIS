using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS;

public partial class LitestreamOASIS : IBoundCommittedHolonReplicaStorageProvider
{
    public OASISResult<IEnumerable<IHolon>> ApplyCommittedHolonReplica(CommittedHolonReplicaRequest request)
        => ApplyCommittedHolonReplicaAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<IEnumerable<IHolon>>> ApplyCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CancellationToken cancellationToken = default)
        => ApplyLitestreamReplicaAsync(request, null, cancellationToken);

    public OASISResult<IEnumerable<IHolon>> ApplyBoundCommittedHolonReplica(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage)
        => ApplyBoundCommittedHolonReplicaAsync(request, expectedStorage).GetAwaiter().GetResult();

    public Task<OASISResult<IEnumerable<IHolon>>> ApplyBoundCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
        => ApplyLitestreamReplicaAsync(request, expectedStorage ?? throw new ArgumentNullException(nameof(expectedStorage)),
            cancellationToken);

    private async Task<OASISResult<IEnumerable<IHolon>>> ApplyLitestreamReplicaAsync(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity? expectedStorage, CancellationToken token)
    {
        var commitEntered = false;
        try
        {
            token.ThrowIfCancellationRequested();
            CommittedHolonReplicaPlan.ValidateNativeDestination(request, expectedStorage);
            var plan = CommittedHolonReplicaPlan.Create(request, ReplicaAuthority);
            if (!IsProviderActivated || ProviderType.Value != ReplicaAuthority)
                throw new InvalidOperationException("Activate the enrolled Litestream database before applying a replica.");

            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(token).ConfigureAwait(false);
            await using var transaction = connection.BeginTransaction(deferred: false);
            var identity = await ReadLitestreamStorageIdentityAsync(connection, transaction, token).ConfigureAwait(false);
            if (expectedStorage != null && identity.BindingFingerprint != expectedStorage.BindingFingerprint)
                return ReplicaFailure("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH", "The Litestream database differs from the enrolled replica store.");

            await using (var receipt = new SqliteCommand(
                "SELECT request_hash, result_json FROM main.oasis_replica_receipts WHERE operation_id=@Id;",
                connection, transaction))
            {
                receipt.Parameters.AddWithValue("@Id", plan.OperationId.ToString("D"));
                await using var reader = await receipt.ExecuteReaderAsync(token).ConfigureAwait(false);
                if (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    if (reader.GetString(0) != plan.Fingerprint)
                        return ReplicaFailure("COSMIC_REPLICA_ACKNOWLEDGEMENT_INVALID", "The Litestream receipt belongs to another request.");
                    return ConditionalHolonAcknowledgement.Create(ConditionalHolonReceipt.Read(reader.GetString(1), plan), plan.Operation);
                }
            }

            var records = new Dictionary<Guid, IHolon>();
            foreach (var node in plan.Nodes.OrderBy(node => node.Snapshot.Id))
            {
                var record = node.Snapshot;
                var current = await ReadLockedReplicaHolonAsync(connection, transaction, record.Id, token).ConfigureAwait(false);
                var hasHead = false;
                await using (var head = new SqliteCommand(@"
SELECT source_id, source_authority, snapshot_json, snapshot_digest, revision_id, hard_deleted
FROM main.oasis_replica_heads WHERE id=@Id;", connection, transaction))
                {
                    head.Parameters.AddWithValue("@Id", record.Id.ToString("D"));
                    await using var reader = await head.ExecuteReaderAsync(token).ConfigureAwait(false);
                    hasHead = await reader.ReadAsync(token).ConfigureAwait(false);
                    if (hasHead)
                    {
                        var evidence = HolonReplicaHeadRecord.Read(record.Id, ReplicaAuthority, reader.GetString(0),
                            reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetBoolean(5)).Evidence;
                        HolonReplicaHeadRecord.ValidateCurrent(record.Id, ReplicaAuthority, current, evidence);
                        if (evidence.SourceId != plan.SourceId || evidence.SourceAuthority != plan.SourceAuthority
                            || evidence.VersionId != record.PreviousVersionId || evidence.Version != record.Version - 1)
                            return ReplicaFailure("COSMIC_REPLICA_LINEAGE_CONFLICT", "The Litestream replica lineage differs from the committed source.");
                    }
                    else if (current != null || record.Version != 1)
                        return ReplicaFailure("COSMIC_REPLICA_LINEAGE_CONFLICT", "The Litestream replica requires an initial source revision.");
                }

                record.ProviderUniqueStorageKey ??= new();
                record.ProviderUniqueStorageKey[ReplicaAuthority] = record.Id.ToString("D");
                record.PreviousVersionProviderUniqueStorageKey?.Remove(ReplicaAuthority);
                record.ProviderMetaData?.Remove(ReplicaAuthority);
                CosmicConcurrency.SetProviderRevisionId(record, ReplicaAuthority, Guid.NewGuid());
                record.InstanceSavedOnProviderType = new NextGenSoftware.Utilities.EnumValue<Core.Enums.ProviderType>(ReplicaAuthority);
                var stored = Des<Holon>(Ser(record))
                    ?? throw new InvalidDataException("The Litestream replica snapshot could not be materialized.");
                plan.ValidateAcknowledgedRecord(stored);
                var hardDelete = plan.Operation == ConditionalHolonOperation.HardDelete;
                if (hardDelete)
                    await DeleteCurrentHolonAsync(connection, transaction, stored.Id, token).ConfigureAwait(false);
                else
                    await WriteReplicaHolonAsync(connection, transaction, stored, current != null, token).ConfigureAwait(false);

                var snapshot = StoredRecordJson.Serialize<IHolon>(stored);
                await using var saveHead = new SqliteCommand(hasHead
                    ? @"UPDATE main.oasis_replica_heads SET source_id=@Source, source_authority=@Authority, snapshot_json=@Json,
snapshot_digest=@Digest, revision_id=@Revision, hard_deleted=@Deleted WHERE id=@Id;"
                    : @"INSERT INTO main.oasis_replica_heads (id,source_id,source_authority,snapshot_json,snapshot_digest,revision_id,hard_deleted)
VALUES (@Id,@Source,@Authority,@Json,@Digest,@Revision,@Deleted);", connection, transaction);
                saveHead.Parameters.AddWithValue("@Id", stored.Id.ToString("D"));
                saveHead.Parameters.AddWithValue("@Source", plan.SourceId);
                saveHead.Parameters.AddWithValue("@Authority", plan.SourceAuthority.ToString());
                saveHead.Parameters.AddWithValue("@Json", snapshot);
                saveHead.Parameters.AddWithValue("@Digest", HolonRecoveryEvidenceJson.Digest(snapshot));
                saveHead.Parameters.AddWithValue("@Revision", CosmicConcurrency.GetProviderRevisionId(stored, ReplicaAuthority)!.Value.ToString("D"));
                saveHead.Parameters.AddWithValue("@Deleted", hardDelete);
                await ExecuteReplicaMutationAsync(saveHead, token).ConfigureAwait(false);
                records.Add(stored.Id, stored);
            }

            foreach (var edge in plan.ChildIds)
                records[edge.Key].Children = edge.Value.Select(id => records[id]).ToList();
            var json = ConditionalHolonReceipt.Write(plan.RootIds.Select(id => records[id]).ToArray(), plan);
            var acknowledged = ConditionalHolonReceipt.Read(json, plan);
            await using (var receipt = new SqliteCommand(
                "INSERT INTO main.oasis_replica_receipts (operation_id,request_hash,result_json) VALUES (@Id,@Hash,@Json);", connection, transaction))
            {
                receipt.Parameters.AddWithValue("@Id", plan.OperationId.ToString("D"));
                receipt.Parameters.AddWithValue("@Hash", plan.Fingerprint);
                receipt.Parameters.AddWithValue("@Json", json);
                await ExecuteReplicaMutationAsync(receipt, token).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            commitEntered = true;
            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            return ConditionalHolonAcknowledgement.Create(acknowledged, plan.Operation);
        }
        catch (Exception cause)
        {
            if (!commitEntered)
                token.ThrowIfCancellationRequested();
            return ReplicaFailure(commitEntered ? "COSMIC_CONDITIONAL_RECONCILIATION_REQUIRED" : "COSMIC_REPLICA_WRITE_FAILED",
                "Litestream replica apply failed.", commitEntered
                    ? new LitestreamReplicaReconciliationException(request.OperationId, cause) : cause);
        }
    }

    private static async Task<Holon?> ReadLockedReplicaHolonAsync(SqliteConnection connection, SqliteTransaction transaction,
        Guid id, CancellationToken token)
    {
        await using var read = new SqliteCommand(
            "SELECT data_json,parent_holon_id,holon_type,is_deleted FROM main.oasis_holons WHERE id=@Id;",
            connection, transaction);
        read.Parameters.AddWithValue("@Id", id.ToString("D"));
        await using var reader = await read.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (!await reader.ReadAsync(token).ConfigureAwait(false))
            return null;
        var holon = Des<Holon>(reader.GetString(0))
            ?? throw new InvalidDataException("The Litestream holon payload cannot be read.");
        var parent = reader.IsDBNull(1) ? Guid.Empty : Guid.ParseExact(reader.GetString(1), "D");
        if (holon.Id != id || holon.ParentHolonId != parent || (int)holon.HolonType != reader.GetInt32(2) || holon.IsDeleted != reader.GetBoolean(3))
            throw new InvalidDataException("The Litestream holon projection differs from its stored snapshot.");
        return holon;
    }

    private static async Task ExecuteReplicaMutationAsync(SqliteCommand command, CancellationToken token)
    {
        if (await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1)
            throw new InvalidDataException("The Litestream replica mutation did not affect exactly one row.");
    }

    private static async Task DeleteCurrentHolonAsync(SqliteConnection connection, SqliteTransaction transaction,
        Guid id, CancellationToken token)
    {
        await using var delete = new SqliteCommand(
            "DELETE FROM main.oasis_holons WHERE id=@Id;", connection, transaction);
        delete.Parameters.AddWithValue("@Id", id.ToString("D"));
        await ExecuteReplicaMutationAsync(delete, token).ConfigureAwait(false);
    }

    private static async Task WriteReplicaHolonAsync(SqliteConnection connection, SqliteTransaction transaction,
        IHolon record, bool alreadyStored, CancellationToken token)
    {
        const string insert = """
            INSERT INTO main.oasis_holons (id, parent_holon_id, holon_type, is_deleted, data_json)
            VALUES (@id, @parent, @type, @deleted, @snapshot);
            """;
        const string update = """
            UPDATE main.oasis_holons SET parent_holon_id=@parent, holon_type=@type, is_deleted=@deleted,
                data_json=@snapshot WHERE id=@id;
            """;
        await using var command = new SqliteCommand(alreadyStored ? update : insert, connection, transaction);
        command.Parameters.AddWithValue("@id", record.Id.ToString("D"));
        command.Parameters.AddWithValue("@parent",
            record.ParentHolonId == Guid.Empty ? DBNull.Value : (object)record.ParentHolonId.ToString("D"));
        command.Parameters.AddWithValue("@type", (int)record.HolonType);
        command.Parameters.AddWithValue("@deleted", record.IsDeleted);
        command.Parameters.AddWithValue("@snapshot", Ser(record));
        await ExecuteReplicaMutationAsync(command, token).ConfigureAwait(false);
    }

    private static OASISResult<IEnumerable<IHolon>> ReplicaFailure(string code, string message, Exception? cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

    private sealed class LitestreamReplicaReconciliationException(Guid operationId, Exception cause)
        : Exception("Litestream replica commit requires reconciliation against the original receipt.", cause),
            INativeMutationReconciliationRequired
    {
        public Guid OperationId { get; } = operationId;
        public string OriginalTransactionId => string.Empty;
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>
/// Atomic optimistic concurrency for PostgreSQL and every PostgreSQL-wire product built on it (Neon, Timescale,
/// CockroachDB, Fly, Nile, pgvector). One Serializable transaction compares the caller's expected provider
/// revisions against the locked authoritative rows, writes the selected graph and stores an idempotency receipt
/// bound to the operation id and the request fingerprint. A replay returns the stored receipt; the same operation
/// id with different content is refused; a stale revision returns COSMIC_CONCURRENCY_CONFLICT without mutating.
/// </summary>
public partial class PostgreSQLOASIS : IConditionalHolonStorageProvider
{
    public OASISResult<IEnumerable<IHolon>> ExecuteConditionalHolonWrite(ConditionalHolonWriteRequest request)
        => ExecuteConditionalHolonWriteAsync(request).GetAwaiter().GetResult();

    public async Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonWriteAsync(
        ConditionalHolonWriteRequest request, CancellationToken cancellationToken = default)
    {
        var commitEntered = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (request.Write.ReplicationEnrollment != null)
                return ConditionalFailure("COSMIC_CONDITIONAL_REPLICATION_UNSUPPORTED", "PostgreSQL does not stage replication deliveries for conditional writes.");
            var authority = ProviderType.Value;  // each inheritor (Neon, CockroachDB, ...) is its own authority
            if (request.Write.Authority != authority)
                return ConditionalFailure("COSMIC_ACCESS_INVALID", "The conditional write targets another provider authority.");
            if (!IsProviderActivated)
                throw new InvalidOperationException("Activate PostgreSQL before committing a conditional write.");
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
            var applied = await ApplyConditionalPartAsync(connection, transaction, request, cancellationToken).ConfigureAwait(false);
            if (applied.IsError) { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); return applied; }
            cancellationToken.ThrowIfCancellationRequested();
            commitEntered = true;
            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            return applied;
        }
        catch (CosmicConcurrencyException cause) { return ConditionalFailure(CosmicConcurrencyException.Code, cause.Message, cause); }
        catch (StorageLifecycleConflictException cause) { return ConditionalFailure(StorageLifecycleConflictException.ErrorCode, cause.Message, cause); }
        catch (Exception cause)
        {
            if (!commitEntered)
                cancellationToken.ThrowIfCancellationRequested();
            return ConditionalFailure(commitEntered ? "COSMIC_CONDITIONAL_RECONCILIATION_REQUIRED" : "COSMIC_CONDITIONAL_WRITE_FAILED",
                "PostgreSQL conditional write failed.", commitEntered
                    ? new PostgreSqlWriteReconciliationException(request.Write.OperationId, cause) : cause);
        }
    }

    /// <summary>Applies one conditional write inside the caller's open transaction (no commit). Returns the
    /// acknowledged roots, or a typed failure; the caller rolls back on failure.</summary>
    private async Task<OASISResult<IEnumerable<IHolon>>> ApplyConditionalPartAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, ConditionalHolonWriteRequest request, CancellationToken cancellationToken)
    {
            var authority = ProviderType.Value;
            var plan = ConditionalHolonPlan.Create(request, authority);

            // The receipt row is the idempotency authority: lock it first so concurrent replays serialize.
            await using (var receipt = new NpgsqlCommand(
                "SELECT request_hash,result_json FROM oasis_write_receipts WHERE operation_id=@id FOR UPDATE", connection, transaction))
            {
                receipt.Parameters.AddWithValue("id", plan.OperationId);
                await using var reader = await receipt.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (reader.GetString(0) != plan.Fingerprint)
                        return ConditionalFailure("COSMIC_OPERATION_ID_REUSED", "The PostgreSQL operation ID belongs to different content.");
                    return ConditionalHolonAcknowledgement.Create(ConditionalHolonReceipt.Read(reader.GetString(1), plan, out _), plan.Operation);
                }
            }

            var previous = new Dictionary<Guid, Holon?>();
            var originals = new Dictionary<Guid, string?>();
            var conflicts = new List<CosmicConcurrencyConflict>();
            var conditions = request.Write.Conditions.ToDictionary(condition => condition.HolonId);
            // Stable lock order across overlapping graphs; no native write retries.
            foreach (var node in plan.Nodes.OrderBy(node => node.Snapshot.Id))
            {
                var id = node.Snapshot.Id;
                var original = await ReadLockedRecordAsync(connection, transaction, "oasis_holons", id).ConfigureAwait(false);
                originals.Add(id, original);
                var current = original == null ? null : await ReadKeyedStoredRecordAsync<Holon>(id, original, 0).ConfigureAwait(false);
                previous.Add(id, current);
                var expected = conditions[id].ExpectedRevisionId;
                var actual = current == null ? (Guid?)null
                    : CosmicConcurrency.GetProviderRevisionId(current, authority) ?? Guid.Empty;
                if (expected != actual)
                    conflicts.Add(new CosmicConcurrencyConflict { HolonId = id, ExpectedRevisionId = expected,
                        ActualRevisionId = actual, ActualVersionId = current?.VersionId, ActualVersion = current?.Version });
            }
            if (conflicts.Count != 0)
                throw new CosmicConcurrencyException(conflicts);

            var now = DateTime.UtcNow;
            var records = new Dictionary<Guid, IHolon>();
            var saving = plan.Operation == ConditionalHolonOperation.Save;
            var mutationStarted = false;
            foreach (var node in plan.Nodes)
            {
                var id = node.Snapshot.Id;
                var old = previous[id];
                if (saving && old?.IsDeleted == true)
                    throw new StorageLifecycleConflictException("An active save cannot overwrite a PostgreSQL tombstone.");
                if (!saving && old == null)
                    throw new InvalidOperationException("A conditional delete requires a current PostgreSQL record.");
                // A delete changes a copy: the previous record must stay untouched for the committed delta.
                var record = saving ? node.Snapshot : StoredRecordJson.Project<Holon>(old!);
                record.ChildRoleManifestJson = HolonChildRolePersistence.Resolve(node,
                    saving ? HolonChildRoleWriteKind.SourceSave : HolonChildRoleWriteKind.SourceDelete,
                    old != null, old?.ChildRoleManifestJson);
                record.Version = old == null ? 1 : checked(old.Version + 1);
                record.PreviousVersionId = old?.VersionId ?? Guid.Empty;
                record.VersionId = Guid.NewGuid();
                record.CreatedDate = old?.CreatedDate ?? now;
                record.CreatedByAvatarId = old?.CreatedByAvatarId ?? plan.ActorId;
                record.CreatedProviderType = old == null ? new(authority) : old.CreatedProviderType;
                record.ModifiedDate = old == null ? DateTime.MinValue : now;
                record.ModifiedByAvatarId = old == null ? Guid.Empty : plan.ActorId;
                record.InstanceSavedOnProviderType = new EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(authority);
                record.ProviderUniqueStorageKey ??= new();
                record.ProviderUniqueStorageKey[authority] = id.ToString("D");
                CosmicConcurrency.SetProviderRevisionId(record, authority, Guid.NewGuid());
                if (plan.Operation == ConditionalHolonOperation.HardDelete)
                {
                    // The acknowledged record is the stamped tombstone; the row itself is removed.
                    MarkTombstone(record, now, plan.ActorId);
                    await DeleteObservedRecordAsync(connection, transaction, "oasis_holons", id, originals[id]!, () => mutationStarted = true).ConfigureAwait(false);
                    records.Add(id, record);
                }
                else if (saving)
                {
                    const string sql = @"INSERT INTO oasis_holons(id,parent_holon_id,holon_type,is_deleted,data_json)
VALUES(@id,@parent_holon_id,@holon_type,@is_deleted,@data_json)
ON CONFLICT(id) DO UPDATE SET parent_holon_id=EXCLUDED.parent_holon_id,holon_type=EXCLUDED.holon_type,
is_deleted=EXCLUDED.is_deleted,modified_date=NOW(),data_json=EXCLUDED.data_json";
                    await using var command = new NpgsqlCommand(sql, connection, transaction);
                    command.Parameters.AddWithValue("id", id);
                    command.Parameters.AddWithValue("parent_holon_id", record.ParentHolonId == Guid.Empty ? (object)DBNull.Value : record.ParentHolonId);
                    command.Parameters.AddWithValue("holon_type", (int)record.HolonType);
                    command.Parameters.AddWithValue("is_deleted", record.IsDeleted);
                    command.Parameters.AddWithValue("data_json", string.Empty);
                    records.Add(id, await WriteRecordInTransactionAsync<IHolon>(command, "oasis_holons", record, static () => { }, node, () => mutationStarted = true).ConfigureAwait(false));
                }
                else
                {
                    MarkTombstone(record, now, plan.ActorId);
                    records.Add(id, await WriteTombstoneAsync(connection, transaction, "oasis_holons", (IHolon)record, originals[id]!, () => mutationStarted = true).ConfigureAwait(false));
                }
            }

            foreach (var edge in plan.ChildIds)
                records[edge.Key].Children = edge.Value.Select(childId => records[childId]).ToList();
            var delta = HolonCommittedDelta.Capture(plan.OperationId, plan.ActorId, plan.Authority, plan.Operation,
                now, previous.Values.OfType<Holon>(), records.Values, retainStoredValues: false);
            var json = ConditionalHolonReceipt.Write(plan.RootIds.Select(id => records[id]).ToArray(), plan, delta);
            var acknowledged = ConditionalHolonReceipt.Read(json, plan, out _);
            await using (var insert = new NpgsqlCommand(
                "INSERT INTO oasis_write_receipts(operation_id,request_hash,result_json) VALUES(@id,@hash,@json)", connection, transaction))
            {
                insert.Parameters.AddWithValue("id", plan.OperationId);
                insert.Parameters.AddWithValue("hash", plan.Fingerprint);
                insert.Parameters.AddWithValue("json", json);
                mutationStarted = true;
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            return ConditionalHolonAcknowledgement.Create(acknowledged, plan.Operation);
    }

    private static OASISResult<IEnumerable<IHolon>> ConditionalFailure(string code, string message, Exception? cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
}

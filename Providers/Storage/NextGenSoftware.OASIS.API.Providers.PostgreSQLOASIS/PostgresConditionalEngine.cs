using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>The row-level operations a PostgreSQL-wire provider supplies to the shared conditional engine. All
/// calls run inside the engine's open Serializable transaction.</summary>
public interface IPostgresConditionalRowStore
{
    ProviderType Authority { get; }
    bool IsActivated { get; }
    NpgsqlConnection CreateConnection();
    /// <summary>Lock and decode the current holon row; the raw token is passed back to tombstone and delete.</summary>
    Task<(Holon? Record, string? Original)> ReadLockedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id);
    Task<IHolon> SaveAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PlannedHolonWrite node, Holon stamped, Action mutationStarting);
    Task<IHolon> TombstoneAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Holon stamped, string original, Action mutationStarting);
    Task HardDeleteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id, string original, Action mutationStarting);
}

/// <summary>Atomic optimistic concurrency, idempotency receipts, unit of work, unique keys and read-only recovery
/// shared by every provider that stores holons in PostgreSQL (PostgreSQLOASIS and its family, pgvector).</summary>
public sealed class PostgresConditionalEngine
{
    /// <summary>Additive, idempotent tables the engine needs (receipts and unique key claims).</summary>
    public const string SchemaSql = @"
CREATE TABLE IF NOT EXISTS oasis_write_receipts (
    operation_id UUID        NOT NULL PRIMARY KEY,
    request_hash TEXT        NOT NULL,
    result_json  TEXT        NOT NULL,
    created_date TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE TABLE IF NOT EXISTS oasis_unique_keys (
    scope     TEXT NOT NULL,
    key_value TEXT NOT NULL,
    holon_id  UUID NOT NULL,
    PRIMARY KEY (scope, key_value)
);
CREATE INDEX IF NOT EXISTS ix_oasis_unique_keys_holon ON oasis_unique_keys(holon_id);";

    private readonly IPostgresConditionalRowStore _store;
    public PostgresConditionalEngine(IPostgresConditionalRowStore store) => _store = store ?? throw new ArgumentNullException(nameof(store));

    private static void MarkTombstone(IHolonBase record, DateTime date, Guid actor)
    { record.IsActive = false; record.DeletedDate = date; record.DeletedByAvatarId = actor;
      NextGenSoftware.OASIS.API.Core.Holons.OChain.OChainStamper.StampDeletion(record as IHolon); }

    public async Task<OASISResult<IEnumerable<IHolon>>> ExecuteWriteAsync(
        ConditionalHolonWriteRequest request, CancellationToken cancellationToken = default)
    {
        var commitEntered = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (request.Write.ReplicationEnrollment != null)
                return ConditionalFailure("COSMIC_CONDITIONAL_REPLICATION_UNSUPPORTED", "PostgreSQL does not stage replication deliveries for conditional writes.");
            var authority = _store.Authority;  // each inheritor (Neon, CockroachDB, ...) is its own authority
            if (request.Write.Authority != authority)
                return ConditionalFailure("COSMIC_ACCESS_INVALID", "The conditional write targets another provider authority.");
            if (!_store.IsActivated)
                throw new InvalidOperationException("Activate PostgreSQL before committing a conditional write.");
            await using var connection = _store.CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
            var applied = await ApplyPartAsync(connection, transaction, request, cancellationToken).ConfigureAwait(false);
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
    internal async Task<OASISResult<IEnumerable<IHolon>>> ApplyPartAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, ConditionalHolonWriteRequest request, CancellationToken cancellationToken)
    {
            var authority = _store.Authority;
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
                var (current, original) = await _store.ReadLockedAsync(connection, transaction, id).ConfigureAwait(false);
                originals.Add(id, original);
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
                    await _store.HardDeleteAsync(connection, transaction, id, originals[id]!, () => mutationStarted = true).ConfigureAwait(false);
                    records.Add(id, record);
                }
                else if (saving)
                    records.Add(id, await _store.SaveAsync(connection, transaction, node, record, () => mutationStarted = true).ConfigureAwait(false));
                else
                {
                    MarkTombstone(record, now, plan.ActorId);
                    records.Add(id, await _store.TombstoneAsync(connection, transaction, record, originals[id]!, () => mutationStarted = true).ConfigureAwait(false));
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

    public async Task<OASISResult<IEnumerable<IHolon>>> ExecuteUnitOfWorkAsync(
        ConditionalHolonUnitOfWorkRequest request, CancellationToken cancellationToken = default)
    {
        var commitEntered = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null) throw new ArgumentNullException(nameof(request));
            var authority = _store.Authority;
            if (request.Write.Authority != authority)
                return ConditionalFailure("COSMIC_AUTHORITY_MISMATCH", "The unit of work belongs to another provider authority.");
            if (request.Write.ReplicationEnrollment != null)
                return ConditionalFailure("COSMIC_CONDITIONAL_REPLICATION_UNSUPPORTED", "PostgreSQL does not stage replication deliveries for conditional writes.");
            if (!_store.IsActivated)
                throw new InvalidOperationException("Activate PostgreSQL before committing a unit of work.");
            var (save, delete) = request.CreatePartRequests();
            if (save == null && delete == null)
                return ConditionalFailure("COSMIC_UNIT_OF_WORK_INVALID", "A unit of work needs at least one entry.");

            await using var connection = _store.CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);

            string? storedHash = null;
            await using (var read = new NpgsqlCommand(
                "SELECT request_hash FROM oasis_write_receipts WHERE operation_id=@id FOR UPDATE", connection, transaction))
            {
                read.Parameters.AddWithValue("id", request.Write.OperationId);
                storedHash = (string?)await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            }
            if (storedHash != null && storedHash != request.ParentFingerprint)
                return ConditionalFailure("COSMIC_OPERATION_ID_REUSED", "The PostgreSQL operation ID belongs to different content.");

            // Each part replays from its own receipt when the parent already committed.
            var saved = save == null ? new OASISResult<IEnumerable<IHolon>>(Array.Empty<IHolon>())
                : await ApplyPartAsync(connection, transaction, save, cancellationToken).ConfigureAwait(false);
            if (saved.IsError) { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); return saved; }
            var deleted = delete == null ? new OASISResult<IEnumerable<IHolon>>(Array.Empty<IHolon>())
                : await ApplyPartAsync(connection, transaction, delete, cancellationToken).ConfigureAwait(false);
            if (deleted.IsError) { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); return deleted; }

            if (storedHash == null)
            {
                var conflict = await ApplyUniqueKeyClaimsAsync(connection, transaction, request, cancellationToken).ConfigureAwait(false);
                if (conflict != null) { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); return conflict; }
                await using var insert = new NpgsqlCommand(
                    "INSERT INTO oasis_write_receipts(operation_id,request_hash,result_json) VALUES(@id,@hash,@json)", connection, transaction);
                insert.Parameters.AddWithValue("id", request.Write.OperationId);
                insert.Parameters.AddWithValue("hash", request.ParentFingerprint);
                insert.Parameters.AddWithValue("json", ConditionalHolonUnitOfWorkRequest.ReceiptKind);
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            commitEntered = true;
            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            var order = request.Entries.Select((entry, index) => (entry.Holon.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
            var combined = saved.Result.Concat(deleted.Result).OrderBy(holon => order.TryGetValue(holon.Id, out var i) ? i : int.MaxValue).ToList();
            return new OASISResult<IEnumerable<IHolon>>(combined) { IsSaved = true };
        }
        catch (CosmicConcurrencyException cause) { return ConditionalFailure(CosmicConcurrencyException.Code, cause.Message, cause); }
        catch (StorageLifecycleConflictException cause) { return ConditionalFailure(StorageLifecycleConflictException.ErrorCode, cause.Message, cause); }
        catch (Exception cause)
        {
            if (!commitEntered) cancellationToken.ThrowIfCancellationRequested();
            return ConditionalFailure(commitEntered ? "COSMIC_WRITE_RECONCILIATION_REQUIRED" : "COSMIC_CONDITIONAL_WRITE_FAILED",
                commitEntered ? "Reconcile the original unit-of-work receipt before another mutation." : "The unit of work did not commit.",
                commitEntered ? new PostgreSqlWriteReconciliationException(request.Write.OperationId, cause) : cause);
        }
    }

    /// <summary>Holder of a unique key, or Guid.Empty.</summary>
    public async Task<OASISResult<Guid>> FindUniqueKeyHolderAsync(string scope, string value, CancellationToken cancellationToken = default)
    {
        var result = new OASISResult<Guid>();
        try
        {
            await using var connection = _store.CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = new NpgsqlCommand("SELECT holon_id FROM oasis_unique_keys WHERE scope=@s AND key_value=@v", connection);
            command.Parameters.AddWithValue("s", scope); command.Parameters.AddWithValue("v", value);
            result.Result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is Guid holder ? holder : Guid.Empty;
        }
        catch (Exception cause) { result.Exception = cause; OASISErrorHandling.HandleError(ref result, "PostgreSQL unique key lookup failed."); }
        return result;
    }

    private static async Task<OASISResult<IEnumerable<IHolon>>?> ApplyUniqueKeyClaimsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, ConditionalHolonUnitOfWorkRequest request, CancellationToken cancellationToken)
    {
        foreach (var entry in request.Entries.Where(entry => entry.Operation != ConditionalHolonOperation.Save))
        {
            await using var release = new NpgsqlCommand("DELETE FROM oasis_unique_keys WHERE holon_id=@h", connection, transaction);
            release.Parameters.AddWithValue("h", entry.Holon.Id);
            await release.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        foreach (var claim in request.UniqueKeys.OrderBy(claim => claim.NativeKey, StringComparer.Ordinal))
        {
            await using (var release = new NpgsqlCommand("DELETE FROM oasis_unique_keys WHERE holon_id=@h AND scope=@s", connection, transaction))
            {
                release.Parameters.AddWithValue("h", claim.HolonId); release.Parameters.AddWithValue("s", claim.Scope);
                await release.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            if (claim.Value == null) continue;
            await using var take = new NpgsqlCommand(
                "INSERT INTO oasis_unique_keys(scope,key_value,holon_id) VALUES(@s,@v,@h) ON CONFLICT(scope,key_value) DO NOTHING", connection, transaction);
            take.Parameters.AddWithValue("s", claim.Scope); take.Parameters.AddWithValue("v", claim.Value); take.Parameters.AddWithValue("h", claim.HolonId);
            if (await take.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 0)
                return ConditionalFailure("COSMIC_UNIQUE_KEY_CONFLICT", "Another record holds the unique key " + claim.Scope + ".");
        }
        return null;
    }

    public async Task<OASISResult<ConditionalHolonWriteOutcome>> ReadOutcomeAsync(
        ConditionalHolonWriteRequest original, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            ArgumentNullException.ThrowIfNull(original);
            var authority = _store.Authority;
            if (original.Write.Authority != authority || original.Write.ReplicationEnrollment != null)
                return ConditionalOutcomeFailure("COSMIC_CONDITIONAL_RECEIPT_REQUEST_INVALID", "The original write does not belong to this PostgreSQL authority.");
            var plan = ConditionalHolonPlan.Create(original, authority);
            if (!_store.IsActivated)
                throw new InvalidOperationException("Activate PostgreSQL before reading its receipt.");

            await using var connection = _store.CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
            await using var command = new NpgsqlCommand(
                "SELECT request_hash,result_json FROM oasis_write_receipts WHERE operation_id=@id", connection, transaction);
            command.Parameters.AddWithValue("id", plan.OperationId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var state = ConditionalHolonReceiptState.Absent;
            HolonCommittedDelta? delta = null;
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                if (reader.GetString(0) != plan.Fingerprint)
                    throw new InvalidDataException("The PostgreSQL receipt differs from the original conditional write.");
                ConditionalHolonReceipt.Read(reader.GetString(1), plan, out delta);
                state = ConditionalHolonReceiptState.Committed;
            }
            return new(new ConditionalHolonWriteOutcome(plan.OperationId, plan.ActorId, authority, plan.Operation, state, delta?.SummaryJson))
                { IsLoaded = true };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            return ConditionalOutcomeFailure("COSMIC_CONDITIONAL_RECEIPT_READ_FAILED", "The PostgreSQL conditional receipt could not be verified.", cause);
        }
    }

    private static OASISResult<ConditionalHolonWriteOutcome> ConditionalOutcomeFailure(string code, string message, Exception? cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

    internal static OASISResult<IEnumerable<IHolon>> ConditionalFailure(string code, string message, Exception? cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
}

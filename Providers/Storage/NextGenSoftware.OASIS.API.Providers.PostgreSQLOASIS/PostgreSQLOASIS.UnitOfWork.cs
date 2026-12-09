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
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>
/// Mixed saves and deletions plus unique key claims in ONE Serializable PostgreSQL transaction. Each half runs
/// through the normal conditional write (revisions, part receipt, delta) under its derived operation id; the
/// parent receipt binds both under the caller's operation id. Nothing commits unless every part does. Shared by
/// every PostgreSQL-wire inheritor.
/// </summary>
public partial class PostgreSQLOASIS : IConditionalHolonUnitOfWorkStorageProvider, ICosmicUniqueKeyStorageProvider
{
    public async Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonUnitOfWorkAsync(
        ConditionalHolonUnitOfWorkRequest request, CancellationToken cancellationToken = default)
    {
        var commitEntered = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null) throw new ArgumentNullException(nameof(request));
            var authority = ProviderType.Value;
            if (request.Write.Authority != authority)
                return ConditionalFailure("COSMIC_AUTHORITY_MISMATCH", "The unit of work belongs to another provider authority.");
            if (request.Write.ReplicationEnrollment != null)
                return ConditionalFailure("COSMIC_CONDITIONAL_REPLICATION_UNSUPPORTED", "PostgreSQL does not stage replication deliveries for conditional writes.");
            if (!IsProviderActivated)
                throw new InvalidOperationException("Activate PostgreSQL before committing a unit of work.");
            var (save, delete) = request.CreatePartRequests();
            if (save == null && delete == null)
                return ConditionalFailure("COSMIC_UNIT_OF_WORK_INVALID", "A unit of work needs at least one entry.");

            await using var connection = CreateConnection();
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
                : await ApplyConditionalPartAsync(connection, transaction, save, cancellationToken).ConfigureAwait(false);
            if (saved.IsError) { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); return saved; }
            var deleted = delete == null ? new OASISResult<IEnumerable<IHolon>>(Array.Empty<IHolon>())
                : await ApplyConditionalPartAsync(connection, transaction, delete, cancellationToken).ConfigureAwait(false);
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
            await using var connection = CreateConnection();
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
}

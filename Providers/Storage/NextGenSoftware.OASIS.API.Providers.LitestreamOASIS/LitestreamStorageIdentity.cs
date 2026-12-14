using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS;

public partial class LitestreamOASIS : ICosmicStorageIdentityProvider
{
    private const Core.Enums.ProviderType ReplicaAuthority = Core.Enums.ProviderType.LitestreamOASIS;

    private const string ProvisionReplicaStorage = """
        CREATE TABLE IF NOT EXISTS oasis_replica_storage_identity (
            slot INTEGER PRIMARY KEY CHECK (slot = 1),
            store_id TEXT NOT NULL
        );
        INSERT INTO oasis_replica_storage_identity (slot, store_id) VALUES (1, @store_id)
            ON CONFLICT (slot) DO NOTHING;
        CREATE TABLE IF NOT EXISTS oasis_replica_receipts (
            operation_id TEXT PRIMARY KEY NOT NULL,
            request_hash TEXT NOT NULL,
            result_json TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS oasis_replica_heads (
            id TEXT PRIMARY KEY NOT NULL,
            source_id TEXT NOT NULL,
            source_authority TEXT NOT NULL,
            snapshot_json TEXT NOT NULL,
            snapshot_digest TEXT NOT NULL,
            revision_id TEXT NOT NULL,
            hard_deleted INTEGER NOT NULL CHECK (hard_deleted IN (0, 1))
        );
        """;

    public async Task<OASISResult<CosmicStorageIdentity>> CaptureStorageIdentityAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsProviderActivated)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_STORAGE_IDENTITY_NOT_READY",
                Message = "Activate the writable Litestream primary before enrolling it for replica delivery." };
        try
        {
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = connection.BeginTransaction(deferred: false);
            await using var provision = new SqliteCommand(ProvisionReplicaStorage, connection, transaction);
            provision.Parameters.AddWithValue("@store_id", Guid.NewGuid().ToString("D"));
            await provision.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            var identity = await ReadLitestreamStorageIdentityAsync(connection, transaction, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            return new(identity);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_STORAGE_IDENTITY_CAPTURE_FAILED",
                Exception = cause, Message = "The Litestream primary identity could not be captured." };
        }
    }

    private static async Task<CosmicStorageIdentity> ReadLitestreamStorageIdentityAsync(
        SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using var lookup = new SqliteCommand(
            "SELECT file FROM pragma_database_list WHERE name='main';", connection, transaction);
        var path = await lookup.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidDataException("A durable Litestream primary database file is required.");

        await using var command = new SqliteCommand(
            "SELECT store_id FROM main.oasis_replica_storage_identity WHERE slot=1;", connection, transaction);
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (!Guid.TryParseExact(value, "D", out var storeId) || storeId == Guid.Empty ||
            value != storeId.ToString("D"))
            throw new InvalidDataException("The Litestream storage identity is missing or invalid.");
        var fingerprint = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("litestream-file-v1:" + Path.GetFullPath(path))));
        return new(ReplicaAuthority, fingerprint, storeId);
    }
}

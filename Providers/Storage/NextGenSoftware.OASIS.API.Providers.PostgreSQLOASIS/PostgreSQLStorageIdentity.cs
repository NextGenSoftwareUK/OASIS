using System;
using System.Data;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

public partial class PostgreSQLOASIS : ICosmicStorageIdentityProvider
{
    private const Core.Enums.ProviderType ReplicaAuthority = Core.Enums.ProviderType.PostgreSQLOASIS;

    private const string ProvisionReplicaStorage = """
        CREATE TABLE IF NOT EXISTS oasis_replica_storage_identity (
            slot smallint PRIMARY KEY CHECK (slot = 1),
            store_id uuid NOT NULL
        );
        INSERT INTO oasis_replica_storage_identity (slot, store_id) VALUES (1, @store_id)
            ON CONFLICT (slot) DO NOTHING;
        CREATE TABLE IF NOT EXISTS oasis_replica_receipts (
            operation_id uuid PRIMARY KEY,
            request_hash text NOT NULL,
            result_json text NOT NULL
        );
        CREATE TABLE IF NOT EXISTS oasis_replica_heads (
            id uuid PRIMARY KEY,
            source_id text NOT NULL,
            source_authority text NOT NULL,
            snapshot_json text NOT NULL,
            snapshot_digest text NOT NULL,
            revision_id text NOT NULL,
            hard_deleted boolean NOT NULL
        );
        """;

    public async Task<OASISResult<CosmicStorageIdentity>> CaptureStorageIdentityAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsProviderActivated || ProviderType.Value != ReplicaAuthority)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_STORAGE_IDENTITY_NOT_READY",
                Message = "Activate PostgreSQL before enrolling its database for replication." };

        try
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            // Serializes first enrollment and concurrent CREATE TABLE on this database.
            await using (var command = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(1869508723, 1);", connection, transaction))
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            await using var provision = new NpgsqlCommand(ProvisionReplicaStorage, connection, transaction);
            provision.Parameters.AddWithValue("store_id", Guid.NewGuid());
            await provision.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            var identity = await ReadPostgreSqlStorageIdentityAsync(connection, transaction, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            return new(identity);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_STORAGE_IDENTITY_CAPTURE_FAILED",
                Exception = cause, Message = "The PostgreSQL store identity could not be captured." };
        }
    }

    private static async Task<CosmicStorageIdentity> ReadPostgreSqlStorageIdentityAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT identity.store_id, current_database(), ns.nspname
            FROM oasis_replica_storage_identity identity
            JOIN pg_class holons ON holons.oid = to_regclass('oasis_holons')
            JOIN pg_namespace ns ON ns.oid = holons.relnamespace
            WHERE identity.slot = 1
                AND holons.relnamespace = (SELECT relnamespace FROM pg_class
                    WHERE oid = to_regclass('oasis_replica_storage_identity'))
                AND holons.relnamespace = (SELECT relnamespace FROM pg_class
                    WHERE oid = to_regclass('oasis_replica_receipts'))
                AND holons.relnamespace = (SELECT relnamespace FROM pg_class
                    WHERE oid = to_regclass('oasis_replica_heads'));
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidDataException("PostgreSQL did not return its enrolled database and replica schema.");

        var storeId = reader.GetGuid(0);
        if (storeId == Guid.Empty)
            throw new InvalidDataException("The PostgreSQL store identity is empty.");
        var database = reader.GetString(1);
        var schema = reader.GetString(2);
        var host = connection.Host.ToLowerInvariant();
        var resource = FormattableString.Invariant($"{host.Length}:{host}:{connection.Port}:{database.Length}:{database}{schema}");
        return new(ReplicaAuthority, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(resource))), storeId);
    }
}

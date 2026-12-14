using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

public partial class PostgreSQLOASIS : ICommittedHolonReplicaReceiptStorageProvider
{
    public async Task<OASISResult<CommittedHolonReplicaReceiptEvidence>> ReadCommittedHolonReplicaReceiptAsync(
        CommittedHolonReplicaReceiptReadRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request == null || ProviderType.Value != ReplicaAuthority || request.ExpectedStorage.Authority != ReplicaAuthority)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_OPTIONS_INVALID",
                Message = "An exact PostgreSQL replica receipt intent and binding are required." };

        try
        {
            if (!IsProviderActivated)
                throw new InvalidOperationException("Activate PostgreSQL before reading replica receipts.");
            var plan = CommittedHolonReplicaReceiptProjection.Prepare(request);
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = await connection.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
            var identity = await ReadPostgreSqlStorageIdentityAsync(connection, transaction, cancellationToken)
                .ConfigureAwait(false);
            if (identity.BindingFingerprint != request.ExpectedStorage.BindingFingerprint)
                return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_STORAGE_MISMATCH",
                    Message = "The physical PostgreSQL database differs from the reviewed replica store." };

            await using var command = new NpgsqlCommand(
                "SELECT request_hash, result_json FROM oasis_replica_receipts WHERE operation_id=@id;",
                connection, transaction);
            command.Parameters.AddWithValue("id", plan.OperationId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var found = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var evidence = CommittedHolonReplicaReceiptProjection.Project(request, plan,
                found ? reader.GetString(0) : null, found ? reader.GetString(1) : null,
                HolonReplicaHeadReadConsistency.NativeSnapshot);
            return new(evidence) { IsLoaded = true };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_UNVERIFIED",
                Exception = cause, Message = "The PostgreSQL replica receipt could not be verified." };
        }
    }
}

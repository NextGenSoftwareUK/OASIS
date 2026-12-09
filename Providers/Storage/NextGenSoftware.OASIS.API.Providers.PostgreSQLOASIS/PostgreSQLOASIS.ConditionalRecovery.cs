using System;
using System.Data;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>
/// Read-only recovery of a conditional write after an uncertain acknowledgement. The durable receipt row, bound to
/// the original operation id and request fingerprint, is the only evidence: Absent is not proof the write was
/// rejected, and nothing here executes, claims or retries the original mutation.
/// </summary>
public partial class PostgreSQLOASIS : IConditionalHolonWriteRecoveryStorageProvider
{
    public async Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConditionalHolonWriteOutcomeAsync(
        ConditionalHolonWriteRequest original, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            ArgumentNullException.ThrowIfNull(original);
            var authority = ProviderType.Value;
            if (original.Write.Authority != authority || original.Write.ReplicationEnrollment != null)
                return ConditionalOutcomeFailure("COSMIC_CONDITIONAL_RECEIPT_REQUEST_INVALID", "The original write does not belong to this PostgreSQL authority.");
            var plan = ConditionalHolonPlan.Create(original, authority);
            if (!IsProviderActivated)
                throw new InvalidOperationException("Activate PostgreSQL before reading its receipt.");

            await using var connection = CreateConnection();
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
}

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Oracle.ManagedDataAccess.Client;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.OracleDBOASIS;

public partial class OracleDBOASIS
{
    // Recommendation 3: one write's target obligations, read from the bound outbox in UTF-8 target order.
    private sealed partial class OracleOutboundOutbox : IHolonReplicationOperationInventoryOutbox
    {
        public Task<OASISResult<HolonReplicationOperationPage>> ReadOperationObligationsAsync(
            HolonReplicationOperationReadRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null || request.ExpectedSource.BindingFingerprint != expectedSource.BindingFingerprint)
                return Task.FromResult(new OASISResult<HolonReplicationOperationPage> { IsError = true, ErrorCount = 1,
                    ErrorCode = "COSMIC_OPERATION_INVENTORY_OPTIONS_INVALID", Message = "An exact explicitly bound source operation is required." });
            return ResultAsync(() => ReadBoundAsync(async (connection, transaction) =>
            {
                var continuation = request.AfterTargetId == null ? string.Empty
                    : "AND UTL_I18N.STRING_TO_RAW(TARGET_ID, 'AL32UTF8') > UTL_I18N.STRING_TO_RAW(:AfterTarget, 'AL32UTF8')";
                await using var command = CreateCommand($@"SELECT {DeliveryColumns}
FROM OASIS_OUTBOUND_DELIVERIES
WHERE OPERATION_ID=:Operation {continuation}
ORDER BY UTL_I18N.STRING_TO_RAW(TARGET_ID, 'AL32UTF8')
FETCH FIRST :PageLimit ROWS ONLY", connection);
                command.Transaction = transaction;
                command.Parameters.Add("Operation", OracleDbType.Raw, 16).Value = request.OperationId.ToByteArray();
                if (request.AfterTargetId != null)
                    command.Parameters.Add("AfterTarget", OracleDbType.Varchar2).Value = request.AfterTargetId;
                command.Parameters.Add("PageLimit", OracleDbType.Int32).Value = request.PageSize + 1;
                var rows = new List<HolonReplicationOperationObligation>(request.PageSize + 1);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var row = ReadDelivery(reader);
                    var payload = CommittedHolonReplicaPayload.ReadForTarget(row.Payload, row.Inspection.TargetId);
                    rows.Add(HolonReplicationOperationObservation.Capture(row.Inspection, payload.SourceId, ReplicaAuthority,
                        payload.ActorId, reader.GetString(4), row.Lease?.ToString("D"), row.Worker, row.LeaseUntil, row.RetryAt, 0,
                        reader.IsDBNull(14) ? null : reader.GetString(14)));
                }
                return new HolonReplicationOperationPage(request, rows.Take(request.PageSize), rows.Count > request.PageSize,
                    HolonReplicaHeadReadConsistency.ReadCommittedValidated);
            }, cancellationToken), cancellationToken);
        }
    }
}

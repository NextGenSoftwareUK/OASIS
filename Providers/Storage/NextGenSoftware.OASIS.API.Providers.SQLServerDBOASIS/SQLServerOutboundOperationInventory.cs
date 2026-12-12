using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Microsoft.Data.SqlClient;

namespace NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS;

public partial class SQLServerDBOASIS
{
    // Recommendation 3: one write's target obligations, read from the bound outbox in UTF-8 target order.
    private sealed partial class SqlServerOutboundOutbox : IHolonReplicationOperationInventoryOutbox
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
                var continuation = request.AfterTargetId == null ? string.Empty : "AND TargetKey > @AfterTarget";
                await using var command = new SqlCommand($@"SELECT TOP (@PageLimit) {DeliveryColumns}
FROM dbo.OASISOutboundDeliveries
WHERE OperationId=@Operation {continuation}
ORDER BY TargetKey", connection, transaction);
                command.Parameters.Add("@Operation", System.Data.SqlDbType.UniqueIdentifier).Value = request.OperationId;
                command.Parameters.Add("@PageLimit", System.Data.SqlDbType.Int).Value = request.PageSize + 1;
                if (request.AfterTargetId != null)
                    command.Parameters.Add("@AfterTarget", System.Data.SqlDbType.VarBinary, 1024).Value = OutboundTargetKey(request.AfterTargetId);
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

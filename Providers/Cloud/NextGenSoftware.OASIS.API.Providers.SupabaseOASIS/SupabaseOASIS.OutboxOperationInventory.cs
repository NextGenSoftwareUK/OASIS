using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS;

public partial class SupabaseOASIS
{
    // Recommendation 3: one write's target obligations through oasis_read_outbound_operation.
    private sealed partial class SupabaseOutboundOutbox : IHolonReplicationOperationInventoryOutbox
    {
        public Task<OASISResult<HolonReplicationOperationPage>> ReadOperationObligationsAsync(
            HolonReplicationOperationReadRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null || request.ExpectedSource.BindingFingerprint != source.BindingFingerprint)
                return Task.FromResult(new OASISResult<HolonReplicationOperationPage> { IsError = true, ErrorCount = 1,
                    ErrorCode = "COSMIC_OPERATION_INVENTORY_OPTIONS_INVALID", Message = "An exact explicitly bound source operation is required." });
            return CallAsync("oasis_read_outbound_operation", new { expected_store = storeId, requested_operation = request.OperationId,
                after_target = request.AfterTargetId, page_limit = request.PageSize + 1 }, root =>
            {
                var rows = new List<HolonReplicationOperationObligation>();
                string? cursor = request.AfterTargetId;
                foreach (var row in root.EnumerateArray())
                {
                    var inspection = InspectRow(row);
                    if (inspection.OperationId != request.OperationId
                        || cursor != null && HolonReplicationRoutePage.CompareTargetIds(inspection.TargetId, cursor) <= 0)
                        throw new InvalidDataException("Supabase returned obligations outside the operation or binary target order.");
                    cursor = inspection.TargetId;
                    var payload = CommittedHolonReplicaPayload.ReadForTarget(row.GetProperty("payload_json").GetString()!, inspection.TargetId);
                    string? Text(string name) => row.GetProperty(name).ValueKind == JsonValueKind.Null ? null : row.GetProperty(name).GetString();
                    long Ticks(string name) => row.GetProperty(name).ValueKind == JsonValueKind.Null ? 0 : row.GetProperty(name).GetDateTimeOffset().UtcTicks;
                    rows.Add(HolonReplicationOperationObservation.Capture(inspection, payload.SourceId, ReplicaAuthority, payload.ActorId,
                        row.GetProperty("payload_digest").GetString()!, Text("lease_token"), Text("worker_id"),
                        Ticks("lease_until"), Ticks("retry_at"), 0, Text("recovery_digest")));
                }
                return new HolonReplicationOperationPage(request, rows.Take(request.PageSize), rows.Count > request.PageSize,
                    HolonReplicaHeadReadConsistency.NativeSnapshot);
            }, cancellationToken);
        }
    }
}

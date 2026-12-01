using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS;

public partial class IPFSOASIS
{
    // Recommendation 3: one write's target obligations from the bound catalogue, read under its lease (no publish).
    private sealed partial class CatalogueOutbox : IHolonReplicationOperationInventoryOutbox
    {
        public Task<OASISResult<HolonReplicationOperationPage>> ReadOperationObligationsAsync(
            HolonReplicationOperationReadRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null || request.ExpectedSource.BindingFingerprint != source.BindingFingerprint)
                return Task.FromResult(new OASISResult<HolonReplicationOperationPage> { IsError = true, ErrorCount = 1,
                    ErrorCode = "COSMIC_OPERATION_INVENTORY_OPTIONS_INVALID", Message = "An exact explicitly bound source operation is required." });
            var operation = request.OperationId.ToString("D");
            return ExecuteAsync(rows =>
            {
                var obligations = new List<HolonReplicationOperationObligation>();
                foreach (var entry in rows.Properties().Where(entry => ReplicaText(entry.Value["operation"]) == operation))
                {
                    if (obligations.Count == 256) throw new InvalidDataException("One operation enrolled more than 256 IPFS deliveries.");
                    var inspection = Inspect(entry);
                    var payload = ReadPayload(entry.Value);
                    var row = entry.Value;
                    obligations.Add(HolonReplicationOperationObservation.Capture(inspection, payload.SourceId, ReplicaAuthority, payload.ActorId,
                        ReplicaText(row["digest"]), row.Value<string>("lease"), row.Value<string>("worker"),
                        row.Value<long?>("leaseUntil") ?? 0, row.Value<long?>("retryAt") ?? 0, 0, row.Value<string>("recoveryDigest")));
                }
                var page = obligations
                    .Where(obligation => request.AfterTargetId == null || HolonReplicationRoutePage.CompareTargetIds(obligation.TargetId, request.AfterTargetId) > 0)
                    .OrderBy(obligation => obligation.TargetId, Comparer<string>.Create(HolonReplicationRoutePage.CompareTargetIds))
                    .Take(request.PageSize + 1).ToArray();
                return (new HolonReplicationOperationPage(request, page.Take(request.PageSize), page.Length > request.PageSize,
                    HolonReplicaHeadReadConsistency.NativeSnapshot), false);
            }, cancellationToken);
        }
    }
}

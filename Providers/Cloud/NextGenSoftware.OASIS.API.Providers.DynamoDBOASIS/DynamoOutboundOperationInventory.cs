using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS;

public partial class DynamoDBOASIS
{
    // Recommendation 3: one write's target obligations, found through its operation index item
    // (written in the same transaction as the deliveries) and read by key in batches.
    private sealed partial class DynamoOutboundOutbox : IHolonReplicationOperationInventoryOutbox
    {
        public Task<OASISResult<HolonReplicationOperationPage>> ReadOperationObligationsAsync(
            HolonReplicationOperationReadRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null || request.ExpectedSource.BindingFingerprint != expected.BindingFingerprint)
                return Task.FromResult(new OASISResult<HolonReplicationOperationPage> { IsError = true, ErrorCount = 1,
                    ErrorCode = "COSMIC_OPERATION_INVENTORY_OPTIONS_INVALID", Message = "An exact explicitly bound source operation is required." });
            return ExecuteAsync(async () =>
            {
                var index = await provider.ReadBoundOutboundItemAsync(OutboundOperationKey(request.OperationId), expected, cancellationToken);
                var obligations = new List<HolonReplicationOperationObligation>();
                if (index != null && index.Count > 0)
                {
                    if (index["operation_id"].S != request.OperationId.ToString("D"))
                        throw new InvalidDataException("The DynamoDB operation index names another operation.");
                    var first = long.Parse(index["first_sequence"].N, CultureInfo.InvariantCulture);
                    var count = int.Parse(index["delivery_count"].N, CultureInfo.InvariantCulture);
                    if (first <= 0 || count <= 0 || count > 256) throw new InvalidDataException("The DynamoDB operation index is invalid.");
                    // Eight maximum-size delivery items plus the identity fit one 4 MiB read.
                    for (var offset = 0; offset < count; offset += 8)
                    {
                        var keys = Enumerable.Range(offset, Math.Min(8, count - offset)).Select(i => OutboundDeliveryKey(first + i)).ToArray();
                        var items = await provider.ReadBoundOutboundItemsAsync(keys, expected, cancellationToken);
                        for (var i = 0; i < keys.Length; i++)
                        {
                            var item = ValidateOutboundDelivery(items[i], first + offset + i)
                                ?? throw new InvalidDataException("A DynamoDB delivery named by the operation index is missing.");
                            var inspection = InspectOutboundDelivery(item, expected);
                            if (inspection.OperationId != request.OperationId)
                                throw new InvalidDataException("A DynamoDB delivery belongs to another operation.");
                            var payload = CommittedHolonReplicaPayload.ReadForTarget(item["payload"].S, inspection.TargetId);
                            obligations.Add(HolonReplicationOperationObservation.Capture(inspection, payload.SourceId, provider.StorageProviderType,
                                payload.ActorId, item["digest"].S, item.GetValueOrDefault("lease")?.S, item.GetValueOrDefault("worker")?.S,
                                ReadOutboundTicks(item, "lease_until"), ReadOutboundTicks(item, "retry_at"), 0,
                                item.GetValueOrDefault("recovery_digest")?.S));
                        }
                    }
                }
                var page = obligations
                    .Where(obligation => request.AfterTargetId == null || HolonReplicationRoutePage.CompareTargetIds(obligation.TargetId, request.AfterTargetId) > 0)
                    .OrderBy(obligation => obligation.TargetId, Comparer<string>.Create(HolonReplicationRoutePage.CompareTargetIds))
                    .Take(request.PageSize + 1).ToArray();
                return new HolonReplicationOperationPage(request, page.Take(request.PageSize), page.Length > request.PageSize,
                    HolonReplicaHeadReadConsistency.ReadCommittedValidated);
            }, cancellationToken);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Cloud.Firestore;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Native = Google.Cloud.Firestore.V1;
using QueryParts = Google.Cloud.Firestore.V1.StructuredQuery.Types;

namespace NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS;

public partial class GoogleCloudOASIS
{
    // Recommendation 3: one write's target obligations. Equality on operationId uses Firestore's automatic
    // single-field index (no composite index); the at most 256 rows are then ordered by binary target id.
    private sealed partial class FirestoreOutbox : IHolonReplicationOperationInventoryOutbox
    {
        public Task<OASISResult<HolonReplicationOperationPage>> ReadOperationObligationsAsync(
            HolonReplicationOperationReadRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null || request.ExpectedSource.BindingFingerprint != expectedSource.BindingFingerprint)
                return Task.FromResult(new OASISResult<HolonReplicationOperationPage> { IsError = true, ErrorCount = 1,
                    ErrorCode = "COSMIC_OPERATION_INVENTORY_OPTIONS_INVALID", Message = "An exact explicitly bound source operation is required." });
            return ExecuteAsync<HolonReplicationOperationPage>(async (database, transaction) =>
            {
                var query = new Native.StructuredQuery
                {
                    Where = new QueryParts.Filter { FieldFilter = new QueryParts.FieldFilter {
                        Field = new QueryParts.FieldReference { FieldPath = "operationId" },
                        Op = QueryParts.FieldFilter.Types.Operator.Equal,
                        Value = new Native.Value { StringValue = request.OperationId.ToString("D") } } },
                    Limit = 257
                };
                query.From.Add(new QueryParts.CollectionSelector { CollectionId = FirestoreOutboxCollection });
                using var call = database.Client.RunQuery(new Native.RunQueryRequest
                {
                    Parent = $"projects/{database.ProjectId}/databases/{database.DatabaseId}/documents",
                    Transaction = transaction,
                    StructuredQuery = query
                });
                var obligations = new List<HolonReplicationOperationObligation>();
                var stream = call.GetResponseStream();
                while (await stream.MoveNextAsync(cancellationToken).ConfigureAwait(false))
                {
                    var document = stream.Current.Document;
                    if (document == null) continue;
                    if (obligations.Count == 256) throw new InvalidDataException("One operation enrolled more than 256 Firestore deliveries.");
                    var inspection = Inspect(database, document);
                    if (inspection.OperationId != request.OperationId)
                        throw new InvalidDataException("Firestore returned a delivery for another operation.");
                    var fields = DecodeFirestoreIdentityFields(document);
                    var payload = CommittedHolonReplicaPayload.ReadForTarget(ReadReplicaReceiptField(document, "payload"), inspection.TargetId);
                    obligations.Add(HolonReplicationOperationObservation.Capture(inspection, payload.SourceId, FirestoreReplicaAuthority,
                        payload.ActorId, ReadReplicaReceiptField(document, "digest"), (string)fields.GetValueOrDefault("lease"),
                        (string)fields.GetValueOrDefault("worker"), ReadDeliveryTicks(fields, "leaseUntil"), ReadDeliveryTicks(fields, "retryAt"), 0,
                        (string)fields.GetValueOrDefault("recoveryDigest")));
                }
                var page = obligations
                    .Where(obligation => request.AfterTargetId == null || HolonReplicationRoutePage.CompareTargetIds(obligation.TargetId, request.AfterTargetId) > 0)
                    .OrderBy(obligation => obligation.TargetId, Comparer<string>.Create(HolonReplicationRoutePage.CompareTargetIds))
                    .Take(request.PageSize + 1).ToArray();
                return (new HolonReplicationOperationPage(request, page.Take(request.PageSize), page.Length > request.PageSize,
                    HolonReplicaHeadReadConsistency.NativeSnapshot), Array.Empty<Native.Write>());
            }, cancellationToken);
        }
    }
}

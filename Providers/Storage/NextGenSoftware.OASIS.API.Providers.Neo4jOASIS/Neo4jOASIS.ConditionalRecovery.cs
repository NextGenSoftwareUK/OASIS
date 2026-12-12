using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using INode = Neo4j.Driver.INode;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : IConditionalHolonReceiptEvidenceStorageProvider
{
    public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConditionalHolonPropertyWriteOutcomeAsync(
        ConditionalHolonPropertyWriteRequest original, CancellationToken cancellationToken = default)
        => ReadOutcomeAsync(original?.WriteRequest, null, false, cancellationToken, propertyWrite: original);

    public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConditionalHolonWriteOutcomeAsync(
        ConditionalHolonWriteRequest original, CancellationToken cancellationToken = default)
        => ReadOutcomeAsync(original, null, false, cancellationToken);

    public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadBoundConditionalHolonWriteOutcomeAsync(
        ConditionalHolonWriteRequest original, CosmicStorageIdentity expectedSource,
        CancellationToken cancellationToken = default)
        => ReadOutcomeAsync(original, expectedSource, true, cancellationToken);

    public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConditionalHolonReceiptEvidenceAsync(
        ConditionalHolonReceiptEvidenceRequest request, CancellationToken cancellationToken = default)
        => ReadOutcomeAsync(request?.Original, request?.ExpectedSource, true, cancellationToken, request);

    private async Task<OASISResult<ConditionalHolonWriteOutcome>> ReadOutcomeAsync(
        ConditionalHolonWriteRequest original, CosmicStorageIdentity expectedSource, bool requireBinding,
        CancellationToken cancellationToken, ConditionalHolonReceiptEvidenceRequest evidenceRequest = null,
        ConditionalHolonPropertyWriteRequest propertyWrite = null)
    {
        var routed = IsConcreteConditionalRequest(original);
        var bound=requireBinding || original?.Write.ReplicationEnrollment?.SourceStorageIdentity!=null || routed;
        var locked=false;
        try
        {
            if(bound){await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);locked=true;}
            cancellationToken.ThrowIfCancellationRequested();
            if (requireBinding && expectedSource == null)
                throw new ArgumentNullException(nameof(expectedSource));
            if(propertyWrite!=null && !ReferenceEquals(propertyWrite.WriteRequest,original))
                throw new ArgumentException("Selected status intent belongs to another base request.");
            var enrolledSource = original?.Write.ReplicationEnrollment?.SourceStorageIdentity;
            if (expectedSource != null && (expectedSource.Authority != Core.Enums.ProviderType.Neo4jOASIS
                || enrolledSource != null && enrolledSource.BindingFingerprint != expectedSource.BindingFingerprint))
                throw new InvalidDataException("The requested source does not match the original operation binding.");
            expectedSource ??= enrolledSource;

            ArgumentNullException.ThrowIfNull(original);
            if (!IsProviderActivated || _driver == null)
                throw new InvalidOperationException("Neo4j provider is not activated.");
            using var session = _driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read));
            // Deliberately no MERGE, claim, preparation, lock or mutation. An
            // absent/incomplete receipt does not establish a terminal rejection.
            using var bindingTransaction=bound ? await session.BeginTransactionAsync(config => config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false):null;
            const string query="MATCH (r:CosmicWriteReceipt {OperationId:$operation}) RETURN r LIMIT 2";
            var parameters=new { operation=original.Write.OperationId.ToString("D") };
            var cursor=bindingTransaction==null ? await session.RunAsync(query,parameters).ConfigureAwait(false)
                :await bindingTransaction.RunAsync(query,parameters).ConfigureAwait(false);
            var rows=await cursor.ToListAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (rows.Count > 1) throw new InvalidDataException("Conditional operation receipt identity is not unique.");
            var actual = original.Write.ConcreteTypes;
            var receiptNode = rows.Count == 1 ? rows[0]["r"].As<INode>() : null;
            var isCommitted = receiptNode?.Properties.ContainsKey("ResultJson") == true;
            if (routed && isCommitted)
            {
                if (!receiptNode.Properties.TryGetValue("ConcreteTypes", out var raw) || raw is not string json)
                    throw new InvalidDataException("The committed receipt has no concrete route capture.");
                var parsed = CosmicConcreteTypeWriteCapture.Parse(json);
                if (parsed.IsError || parsed.Result == null || actual != null && actual.Fingerprint != parsed.Result.Fingerprint)
                    throw new InvalidDataException("The durable concrete route capture is invalid.", parsed.Exception);
                actual = parsed.Result;
            }
            if (bound)
            {
                var identityCursor = await bindingTransaction.RunAsync("CALL db.info() YIELD id,name RETURN id,name").ConfigureAwait(false);
                var identity = ReadStorageIdentity(await identityCursor.ToListAsync().ConfigureAwait(false), _storageDriverEndpoint);
                if (expectedSource != null && identity.BindingFingerprint != expectedSource.BindingFingerprint
                    || actual != null && identity.BindingFingerprint != actual.Catalog.StorageIdentity.BindingFingerprint)
                    throw new InvalidDataException("The receipt source differs from the held Neo4j store.");
            }
            if (routed && !isCommitted)
            {
                if (original.Write.Authority != Core.Enums.ProviderType.Neo4jOASIS)
                    throw new ArgumentException("Conditional request belongs to another authority.");
                _ = ConditionalHolonPlan.ObservationFingerprint(original);
                return new OASISResult<ConditionalHolonWriteOutcome>(new ConditionalHolonWriteOutcome(
                    original.Write.OperationId, original.Write.ActorId, original.Write.Authority, original.Operation,
                    ConditionalHolonReceiptState.Absent, null, null)) { IsLoaded = true };
            }

            original = BindConditionalRequestCapture(original, actual);
            if (propertyWrite != null && !ReferenceEquals(propertyWrite.WriteRequest, original))
                propertyWrite = new ConditionalHolonPropertyWriteRequest(original, propertyWrite.Selections);

            var authority = Core.Enums.ProviderType.Neo4jOASIS;
            var plan = propertyWrite != null ? ConditionalHolonPlan.CreatePropertyWrite(propertyWrite, authority, actual)
                : original.Write.ReplicationEnrollment == null ? ConditionalHolonPlan.Create(original, authority, actual)
                : ConditionalHolonPlan.CreateReplicating(original, authority, original.Write.ReplicationEnrollment, actual);
            HolonCommittedDelta delta = null;
            ConditionalHolonReceiptEvidence evidence = null;
            var state = ConditionalHolonReceiptState.Absent;
            if (rows.Count == 1)
            {
                var receipt = rows[0]["r"].As<INode>();
                if (receipt.Properties.TryGetValue("ResultJson", out var stored))
                {
                    if (!receipt.Properties.TryGetValue("Fingerprint", out var fingerprint)
                        || fingerprint is not string intent || intent != plan.Fingerprint)
                        throw new InvalidDataException("Receipt is not bound to the original conditional intent.");
                    if (stored is not string json) throw new InvalidDataException("Stored conditional receipt is invalid.");
                    // Reuse the execution owner's pure integrity/actor/authority/
                    // topology/revision validator without its write-path lookup.
                    var verifiedRoots = ConditionalHolonReceipt.Read(json, plan, out delta);
                    if (evidenceRequest != null) evidence = ConditionalHolonReceiptEvidenceProjection.Create(evidenceRequest, verifiedRoots);
                    state = ConditionalHolonReceiptState.Committed;
                }
            }
            return new OASISResult<ConditionalHolonWriteOutcome>(new ConditionalHolonWriteOutcome(
                plan.OperationId, plan.ActorId, plan.Authority, plan.Operation, state, delta?.SummaryJson, evidence)) { IsLoaded = true };
        }
        catch (Exception cause)
        {
            return new OASISResult<ConditionalHolonWriteOutcome> { IsError = true, ErrorCount = 1,
                ErrorCode = cause is OperationCanceledException ? "COSMIC_OPERATION_STATUS_CANCELLED" : "COSMIC_OPERATION_STATUS_UNVERIFIED",
                Message = "The original conditional operation receipt could not be verified.", Exception = cause };
        }
        finally {if(locked)_lifecycleGate.Release();}
    }
}

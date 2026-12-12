using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : IConditionalHolonReceiptEvidenceStorageProvider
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

    private Task<OASISResult<ConditionalHolonWriteOutcome>> ReadOutcomeAsync(
        ConditionalHolonWriteRequest original,CosmicStorageIdentity expectedSource,bool requireBinding,
        CancellationToken cancellationToken,ConditionalHolonReceiptEvidenceRequest evidenceRequest=null,
        ConditionalHolonPropertyWriteRequest propertyWrite=null)
        =>ReadConcreteConditionalOutcomeAsync(original,expectedSource,requireBinding,cancellationToken,evidenceRequest,propertyWrite);

}

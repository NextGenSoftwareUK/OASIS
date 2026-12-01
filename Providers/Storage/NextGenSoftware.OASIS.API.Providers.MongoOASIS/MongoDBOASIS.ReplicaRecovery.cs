using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : ICommittedHolonReplicaInitializationRecoveryStorageProvider, IBoundCommittedHolonReplicaInitializationRecoveryStorageProvider
{
    public Task<OASISResult<System.Collections.Generic.IEnumerable<IHolon>>> InitializeBoundCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
    {
        System.ArgumentNullException.ThrowIfNull(expectedStorage);
        return ApplyReplicaAsync(request, true, expectedStorage, cancellationToken);
    }

    public Task<OASISResult<HolonReplicaInitializationOutcome>> ReadBoundReplicaInitializationOutcomeAsync(
        CommittedHolonReplicaRequest original, CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
    {
        System.ArgumentNullException.ThrowIfNull(expectedStorage);
        return IsProviderActivated && _holonRepository is HolonRepository repository
            ? repository.ReadReplicaInitializationOutcomeAsync(original, cancellationToken, expectedStorage)
            : Task.FromResult(new OASISResult<HolonReplicaInitializationOutcome> { IsError = true, ErrorCount = 1,
                ErrorCode = "COSMIC_INITIALIZATION_STATUS_UNVERIFIED", Message = "Activate the bound provider before receipt inspection." });
    }

    public Task<OASISResult<HolonReplicaInitializationOutcome>> ReadReplicaInitializationOutcomeAsync(CommittedHolonReplicaRequest original,CancellationToken cancellationToken=default)
        =>IsProviderActivated && _holonRepository is HolonRepository repository
            ?repository.ReadReplicaInitializationOutcomeAsync(original,cancellationToken)
            :Task.FromResult(new OASISResult<HolonReplicaInitializationOutcome>{IsError=true,ErrorCount=1,ErrorCode="COSMIC_INITIALIZATION_STATUS_UNVERIFIED",Message="Activate the bound provider before receipt inspection."});
}

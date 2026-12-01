using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal async Task<(CommittedHolonReplicaPlan Plan, ConcreteReadOwner Owner, CosmicConcreteTypeWriteCapture Capture)>
        PrepareHeldConcreteReplicaAsync(IClientSessionHandle session, CommittedHolonReplicaRequest request,
            bool initialize, CosmicStorageIdentity expectedStorage, Func<AggregateOptions> options, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.SourceConcreteTypes == null)
            throw new InvalidDataException("A held concrete replica plan requires a concrete source descriptor.");
        var (owner, capture) = await CaptureConcreteReplicaTargetAsync(session, request, expectedStorage, options, token)
            .ConfigureAwait(false);
        var plan = initialize
            ? CommittedHolonReplicaPlan.CreateInitialBaseline(request, ProviderType.MongoDBOASIS, null, capture)
            : CommittedHolonReplicaPlan.Create(request, ProviderType.MongoDBOASIS, null, capture);
        return (plan, owner, capture);
    }

    private async Task<(ConcreteReadOwner Owner, CosmicConcreteTypeWriteCapture Capture)> CaptureConcreteReplicaTargetAsync(
        IClientSessionHandle session, CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage,
        Func<AggregateOptions> options, CancellationToken token)
    {
        if (expectedStorage == null)
            throw new InvalidDataException("Concrete replica delivery requires its reviewed native target binding.");

        CommittedHolonReplicaPlan.ValidateNativeDestination(request, expectedStorage);
        await ValidateReplicaStorageBindingAsync(NativeTransactionDatabase, session, expectedStorage, token,
            "COSMIC_REPLICA_STORAGE_BINDING").ConfigureAwait(false);
        var owner = await CaptureConcreteReadOwnerAsync(session, options, token).ConfigureAwait(false);
        var graph = HolonGraphWritePlan.Create(request.Roots, request.SaveChildren, request.Recursive, request.MaxChildDepth, 0);
        var captured = request.SourceConcreteTypes.CaptureReceiver(owner.Catalog, graph.Nodes.Select(node => node.Snapshot));
        if (captured.IsError || !captured.IsLoaded || captured.Result == null)
            throw new InvalidDataException("The delivery has no admitted concrete capture on this native target.", captured.Exception);

        token.ThrowIfCancellationRequested();
        return (owner, captured.Result);
    }
}

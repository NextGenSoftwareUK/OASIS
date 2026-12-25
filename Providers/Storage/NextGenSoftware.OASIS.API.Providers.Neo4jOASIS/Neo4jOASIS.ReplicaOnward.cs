using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    /// <summary>Queues a change received from another store for this store's other approved destinations, in the
    /// receiving transaction and under the original operation id. The origin, and every destination the origin already
    /// queued for, are left out, so a change never travels back.</summary>
    private static async Task WriteOnwardObligationsAsync(IAsyncTransaction transaction, CommittedHolonReplicaRequest received,
        CosmicStorageIdentity self, List<IHolon> acknowledgedRoots, IReadOnlyCollection<Guid> records)
    {
        // Without the origin's routes and this store's own identity it cannot be known who already has the change.
        if (received == null || self == null || received.NativeRoutes.Count == 0)
        {
            await NeoDestinationBindings.UnfillUnqueuedAsync(transaction).ConfigureAwait(false);
            return;
        }
        var origin = received.NativeRoutes[0];
        var holders = new HashSet<string>(received.NativeRoutes.Select(route => route.TargetStorage.BindingFingerprint),
            StringComparer.Ordinal) { origin.SourceStorage.BindingFingerprint };
        // Limit: a change carrying concrete types is not queued onward, so other files are left incomplete.
        if (received.SourceConcreteTypes != null)
        {
            await NeoDestinationBindings.UnfillUnqueuedAsync(transaction, self, holders).ConfigureAwait(false);
            return;
        }
        // Held before the approvals are read, so a file registered at the same time is seen.
        await NeoDestinationBindings.LockSequenceAsync(transaction).ConfigureAwait(false);
        var onward = (await NeoDestinationBindings.ReadApprovedAsync(transaction, self).ConfigureAwait(false))
            .Where(route => !holders.Contains(route.TargetStorage.BindingFingerprint))
            .Select(route => new HolonReplicationRouteBinding(self, route.TargetStorage, origin.PolicyBinding))
            .ToList();
        if (onward.Count > 0)
        {
            var enrollment = new HolonReplicationEnrollment(onward[0].SourceId, onward.Select(route => route.TargetId), self, onward);
            var payload = CommittedHolonReplicaPayload.Capture(new CommittedHolonReplicaRequest(received.OperationId,
                enrollment.SourceId, Core.Enums.ProviderType.Neo4jOASIS, received.ActorId, received.Operation,
                acknowledgedRoots, received.SaveChildren, received.Recursive, received.MaxChildDepth, enrollment.NativeRoutes));
            var previous = await AdvanceSequenceAsync(transaction, enrollment.TargetIds.Count).ConfigureAwait(false);
            await NeoDestinationBindings.UnfillMissedAsync(transaction, enrollment, holders).ConfigureAwait(false);
            await CreateObligationsAsync(transaction, received.OperationId, enrollment, Core.Enums.ProviderType.Neo4jOASIS,
                received.ActorId, payload, previous).ConfigureAwait(false);
        }
        await (await transaction.RunAsync("MATCH (r:CosmicReplicaHead) WHERE r.HolonId IN $ids SET r.Forwarded=true",
            new { ids = records.Select(id => id.ToString()).ToArray() }).ConfigureAwait(false))
            .ConsumeAsync().ConfigureAwait(false);
    }
}

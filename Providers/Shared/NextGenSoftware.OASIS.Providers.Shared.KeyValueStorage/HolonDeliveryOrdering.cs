#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>
    /// Delivery order is kept per record, not per target: a lineage needs its own writes in order, and unrelated records
    /// need none. An outbox walks a target's unfinished obligations in sequence and claims the first due one that shares no
    /// record with an earlier unfinished one, so a held record stops only the writes that depend on it.
    /// </summary>
    public static class HolonDeliveryOrdering
    {
        /// <summary>How many unfinished obligations one claim looks past; a target with more held than this waits.</summary>
        public const int Window = 200;

        public static HashSet<Guid> Records(string payload, string targetId)
        {
            var delivery = CommittedHolonReplicaPayload.ReadForTarget(payload, targetId);
            return HolonGraphWritePlan.Create(delivery.Roots, delivery.SaveChildren, delivery.Recursive, delivery.MaxChildDepth, 0)
                .Nodes.Select(node => node.Snapshot.Id).ToHashSet();
        }
    }
}

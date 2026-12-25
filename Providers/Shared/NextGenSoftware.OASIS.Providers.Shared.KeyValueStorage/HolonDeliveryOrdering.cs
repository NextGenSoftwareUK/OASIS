#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>An outbox that can deliver per record. It claims strictly in sequence until the host sets the sequence from
    /// the OASISHyperDriveConfig setting of the same name.</summary>
    public interface IPerRecordDeliveryOutbox
    {
        long PerRecordDeliveryFromSequence { get; set; }
    }

    /// <summary>
    /// With per-record delivery on, order is kept per record, not per target: a lineage needs its own writes in order, and
    /// unrelated records need none. An outbox walks a target's unfinished obligations in sequence and claims the first due
    /// one that shares no record with an earlier unfinished one, so a held record stops only the writes that depend on it.
    /// </summary>
    public static class HolonDeliveryOrdering
    {
        /// <summary>How many unfinished obligations one claim looks past; a target with more held than this waits.</summary>
        public const int Window = 200;

        /// <summary>The one rule for whether anything may pass a route's first unfinished obligation: only when per-record
        /// delivery is switched on and that obligation is at or after the configured sequence. The first unfinished
        /// obligation is the oldest one, so a route with any older held (preserved) delivery is left exactly as it is.</summary>
        public static bool MayPassHeldHead(long headSequence, long perRecordFromSequence)
            => perRecordFromSequence > 0 && headSequence >= perRecordFromSequence;

        public static HashSet<Guid> Records(string payload, string targetId)
        {
            var delivery = CommittedHolonReplicaPayload.ReadForTarget(payload, targetId);
            return HolonGraphWritePlan.Create(delivery.Roots, delivery.SaveChildren, delivery.Recursive, delivery.MaxChildDepth, 0)
                .Nodes.Select(node => node.Snapshot.Id).ToHashSet();
        }
    }
}

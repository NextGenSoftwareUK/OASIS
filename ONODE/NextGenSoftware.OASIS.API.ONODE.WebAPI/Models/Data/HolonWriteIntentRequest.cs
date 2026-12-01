using System;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data
{
    public interface IHolonWriteIntentRequest
    {
        Guid? OperationId { get; set; }
        int? ReplicationTimeoutMs { get; set; }
        Dictionary<Guid, Guid?> ExpectedRevisions { get; set; }
        string ProviderType { get; set; }
        bool SetGlobally { get; set; }
        int MaxChildDepth { get; set; }
    }

    /// <summary>Conditional V2 write intent. Identity and roles come from authentication.</summary>
    public abstract class HolonWriteIntentRequest : BaseHolonRequest, IHolonWriteIntentRequest
    {
        /// <summary>Stable nonempty operation identity; retain it for outcome reconciliation.</summary>
        public Guid? OperationId { get; set; }

        /// <summary>With WaitForAutoReplicationResult, how long to wait for outbox replication (0-30000 ms, default 10000).
        /// The committed write is never failed by the wait; the result reports replication in MetaData.</summary>
        public int? ReplicationTimeoutMs { get; set; }

        /// <summary>Provider revision per selected ID. Null means create-only;
        /// Guid.Empty is an actual legacy revision, not absence.</summary>
        public Dictionary<Guid, Guid?> ExpectedRevisions { get; set; }

        public bool SaveChildren { get; set; } = true;
    }
}

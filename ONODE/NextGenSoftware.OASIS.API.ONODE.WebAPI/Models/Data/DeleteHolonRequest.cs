
using System;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data
{
    public class DeleteHolonRequest : BaseLoadHolonRequest, IHolonWriteIntentRequest
    {
        public Guid Id { get; set; }
        /// <summary>With WaitForAutoReplicationResult, how long to wait for outbox replication (0-30000 ms, default 10000).</summary>
        public int? ReplicationTimeoutMs { get; set; }
        public string ProviderKey { get; set; }
        public bool SoftDelete { get; set; } = true;
        public Guid? OperationId { get; set; }
        public Dictionary<Guid, Guid?> ExpectedRevisions { get; set; }
    }
}

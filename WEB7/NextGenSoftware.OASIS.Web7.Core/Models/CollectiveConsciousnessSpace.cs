using System;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.Web7.Core.Models
{
    /// <summary>A shared intention field where multiple consenting symbiosis sessions co-create in real time.</summary>
    public class CollectiveConsciousnessSpace
    {
        public Guid Id { get; set; }

        public string Name { get; set; }

        /// <summary>The avatar that created the space. Empty for spaces stored before creators were recorded.</summary>
        public Guid CreatorAvatarId { get; set; }

        /// <summary>The participating session ids. Returned only to the creator.</summary>
        public List<Guid> ParticipantSessionIds { get; set; } = new List<Guid>();

        /// <summary>The avatars that joined a session to the space. Returned only to the creator.</summary>
        public List<Guid> MemberAvatarIds { get; set; } = new List<Guid>();

        /// <summary>How many sessions take part.</summary>
        public int ParticipantCount { get; set; }

        /// <summary>The aggregate (mean) intention state across every consenting participant - never any individual's raw signal.</summary>
        public IntentionState AggregateState { get; set; }

        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    }
}

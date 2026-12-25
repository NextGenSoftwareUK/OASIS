namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>
    /// Per-avatar limits on messaging. Each avatar has one allowance record per kind (sends, group invitations) in the
    /// store. A send or invitation reserves its share on that record in one write that commits only while the record
    /// is unchanged since it was read, so the limits hold across every ONODE instance, however many sends arrive
    /// together, and survive a restart. A send or invitation past a limit is refused with the error code
    /// <c>MESSAGE_RATE_LIMITED</c> (WEB4 answers 429 with a <c>Retry-After</c> header). A value of 0 or less turns
    /// that one limit off.
    /// </summary>
    public class MessagingSettings
    {
        /// <summary>Most messages (direct, group and chat) one avatar can send in any 60 second window.</summary>
        public int MaxSendsPerMinute { get; set; } = 60;
        /// <summary>Most messages (direct, group and chat) one avatar can send in any 24 hour window.</summary>
        public int MaxSendsPerDay { get; set; } = 5000;
        /// <summary>Most group invitations (people added when a group is created or members are added) one avatar can make in any 24 hour window.</summary>
        public int MaxGroupInvitesPerDay { get; set; } = 200;
    }
}

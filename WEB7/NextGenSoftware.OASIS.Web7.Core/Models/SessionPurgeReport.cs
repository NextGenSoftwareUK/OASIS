namespace NextGenSoftware.OASIS.Web7.Core.Models
{
    /// <summary>What a purge of stored Ephemeral sessions found and did.</summary>
    public class SessionPurgeReport
    {
        public int Sessions { get; set; }
        public int Matched { get; set; }
        public int Deleted { get; set; }
        public int Failed { get; set; }
        /// <summary>Records left alone because their owner, retention, active flag or start time could not be read.</summary>
        public int Skipped { get; set; }
    }
}

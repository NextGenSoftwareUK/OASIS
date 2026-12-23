namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>WEB4 billing block leases: plain counted requests are taken from a block held in memory instead of writing the
    /// ledger once per request. Set in OASIS_DNA.json under OASIS.BillingBlockLeases (on Railway edit OASIS_DNA_JSON).</summary>
    public class BillingBlockLeaseSettings
    {
        /// <summary>Off by default. Needs HyperDrive V2 and a storage provider that reports its database time. Read at start-up.</summary>
        public bool Enabled { get; set; }
    }
}

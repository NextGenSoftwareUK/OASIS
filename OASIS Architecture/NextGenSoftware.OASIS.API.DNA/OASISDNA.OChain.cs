using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>
    /// OCHAIN: tamper-evident, publicly provable holons. Set in OASIS_DNA.json under OASIS.OChain. Everything is off by default.
    /// A holon is covered when Enabled is true and it matches any of the Cover settings, or already carries a stamp.
    /// Current-only holons are never covered. Design: Docs/Devs/OCHAIN_DESIGN.md.
    /// </summary>
    public class OChainSettings
    {
        /// <summary>Master switch. Default false: no stamps are made or checked.</summary>
        public bool Enabled { get; set; } = false;
        /// <summary>Cover every holon. Default false.</summary>
        public bool CoverAllHolons { get; set; } = false;
        /// <summary>Cover holons owned by these avatar ids.</summary>
        public List<string> CoveredAvatarIds { get; set; } = new List<string>();
        /// <summary>Cover holons saved by these apps (the X-OASIS-App-Id of the request).</summary>
        public List<string> CoveredAppIds { get; set; } = new List<string>();
        /// <summary>Cover these holon types, by HolonType name.</summary>
        public List<string> CoveredHolonTypes { get; set; } = new List<string>();
        /// <summary>HyperDrive checks the stamp of each stamped holon it reads and moves to another provider when it does not match. Default true (only applies when Enabled).</summary>
        public bool VerifyReplicasOnRead { get; set; } = true;
        /// <summary>HyperDrive writes a good copy back over a broken replica. Default true (only applies when VerifyReplicasOnRead is on).</summary>
        public bool RepairBrokenReplicas { get; set; } = true;
        /// <summary>Largest subtree that one verification or proof may walk. Above it the request is refused, never cut short. Default 10000.</summary>
        public int MaxSubtreeHolons { get; set; } = 10000;
    }
}

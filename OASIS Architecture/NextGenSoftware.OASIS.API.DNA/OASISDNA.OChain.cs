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
        /// <summary>Publishes a hash of each hour's changes to one or more chains.</summary>
        public OChainAnchoringSettings Anchoring { get; set; } = new OChainAnchoringSettings();
    }

    /// <summary>OCHAIN anchoring. Each write costs a transaction fee, so it is off by default and refuses main networks.</summary>
    public class OChainAnchoringSettings
    {
        /// <summary>Anchor every finished hour. Default false. Needs OChain.Enabled.</summary>
        public bool Enabled { get; set; } = false;
        /// <summary>Chain providers to write to, by ProviderType name, for example SolanaOASIS. Each gets its own transaction.</summary>
        public List<string> Providers { get; set; } = new List<string>();
        /// <summary>Allow chains that are not known test networks. Default false. Costs real money: needs the owner's approval.</summary>
        public bool AllowMainnet { get; set; } = false;
        /// <summary>Most holons in one batch. A busier hour is split. Default and maximum 65536.</summary>
        public int MaxLeavesPerAnchor { get; set; } = 65536;
        /// <summary>How many finished hours each run looks back for hours that still need anchoring. Default 48.</summary>
        public int LookBackHours { get; set; } = 48;
        /// <summary>How often one batch is sent to one chain before the job gives up on it. A Wizard can still retry it. Default 5.</summary>
        public int MaxAttemptsPerAnchor { get; set; } = 5;
        /// <summary>Most anchor transactions in any 24 hours, on all chains together, hourly and on-demand. Default 48.</summary>
        public int MaxTransactionsPerDay { get; set; } = 48;
        /// <summary>Most that one anchor transaction may cost on a main network, in that chain's coin (for example 0.001 ETH). Default 0: nothing is sent, even with AllowMainnet on.</summary>
        public decimal MainnetMaxFeePerTransaction { get; set; } = 0;
        /// <summary>Most that all anchor transactions on one main network may cost in any 24 hours, in that chain's coin. Default 0: nothing is sent, even with AllowMainnet on.</summary>
        public decimal MainnetMaxFeePerDay { get; set; } = 0;
        /// <summary>Minutes between runs. Default 60.</summary>
        public int IntervalMinutes { get; set; } = 60;
    }
}

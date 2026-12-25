namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>
    /// NFT settings. Set in OASIS_DNA.json under OASIS.NFT (on Railway, the OASIS_DNA_JSON variable).
    /// </summary>
    public class NFTSettings
    {
        /// <summary>The value <see cref="MaximumNumberToMint"/> takes when the DNA leaves it out or sets it below 1.</summary>
        public const int DefaultMaximumNumberToMint = 1024;

        /// <summary>
        /// The most NFTs one mint or remint request may create on chain, counting every Web3 entry and its own
        /// NumberToMint. A larger request is refused before any mint list is built or any provider is called.
        /// Default 1024: the same as OLand.MaximumParcelsPerOrder, so every OLAND order can still be issued in one
        /// request, while one request can no longer ask for millions of on-chain mints. Keep it at least as large as
        /// OLand.MaximumParcelsPerOrder. A value below 1 means the default.
        /// </summary>
        public int MaximumNumberToMint { get; set; } = DefaultMaximumNumberToMint;

        /// <summary>The value <see cref="PaidPlanMaximumNumberToMint"/> takes when the DNA leaves it out or sets it below 1.</summary>
        public const int DefaultPaidPlanMaximumNumberToMint = 10;

        /// <summary>Whether avatars on a paid plan may mint yet. While false only Wizards and the node's own paid orders
        /// mint, and a paid user is told it is not available yet.</summary>
        public bool PaidPlanMintingEnabled { get; set; } = false;

        /// <summary>The most NFTs one request may create for an avatar that is not a Wizard. Below 1 means the default.</summary>
        public int PaidPlanMaximumNumberToMint { get; set; } = DefaultPaidPlanMaximumNumberToMint;

        /// <summary>The chains (ProviderType names) an avatar that is not a Wizard may mint on, because this node pays the
        /// fee. An array, so a configured list replaces the default rather than adding to it.</summary>
        public string[] PaidPlanMintChains { get; set; } = { "SolanaOASIS" };

        /// <summary>Where the data of an NFT minted by an avatar that is not a Wizard may be saved. A chain here would be a
        /// transaction this node pays for.</summary>
        public string[] PaidPlanMintStorageProviders { get; set; } =
            { "Default", "None", "MongoDBOASIS", "SQLLiteDBOASIS", "SQLServerDBOASIS", "Neo4jOASIS", "IPFSOASIS", "PinataOASIS" };
    }
}

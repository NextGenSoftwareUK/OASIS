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
    }
}

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys
{
    /// <summary>Asks for the text to sign to prove a wallet.</summary>
    public class WalletLinkChallengeRequest
    {
        /// <summary>The chain, as a ProviderType name (EthereumOASIS, SolanaOASIS, TRONOASIS, BitcoinOASIS or any EVM chain).</summary>
        public string ProviderType { get; set; }

        /// <summary>The address to prove.</summary>
        public string WalletAddress { get; set; }

        /// <summary>The site that asks, for example https://oasisomniverse.one. Leave it out in a browser: the request's Origin header is used.</summary>
        public string Origin { get; set; }
    }

    /// <summary>The signature that finishes a wallet link challenge.</summary>
    public class LinkWalletWithSignatureRequest
    {
        /// <summary>The nonce that came with the text.</summary>
        public string Nonce { get; set; }

        /// <summary>The signature the wallet app made over exactly that text.</summary>
        public string Signature { get; set; }
    }
}

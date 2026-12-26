namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.NFT
{
    /// <summary>What get-nft-provider-from-provider-type reports about a registered NFT provider. The provider object
    /// itself, and its configuration, is never returned.</summary>
    public class NFTProviderDescription
    {
        public string ProviderType { get; set; }
        public string ProviderName { get; set; }
        public string ProviderDescription { get; set; }
        public bool IsProviderActivated { get; set; }
    }
}

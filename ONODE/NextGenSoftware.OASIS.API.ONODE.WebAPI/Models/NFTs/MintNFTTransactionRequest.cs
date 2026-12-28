using System;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.NFT
{
    public class MintNFTTransactionRequest
    {
        public string CollectionPublicKey { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public byte[] Image { get; set; }
        public string ImageUrl { get; set; }
        public byte[] Thumbnail { get; set; }
        public string ThumbnailUrl { get; set; }
        public decimal Price { get; set; }
        public string Symbol { get; set; }
        public decimal Discount { get; set; }
        public string MemoText { get; set; }
        // public string Token { get; set; } //TODO: Should be dervied from the OnChainProvider so may not need this?
        public int NumberToMint { get; set; }
        public bool StoreNFTMetaDataOnChain { get; set; }
        public Dictionary<string, object> MetaData { get; set; }
        public string OffChainProvider { get; set; }
        public string OnChainProvider { get; set; }
        public string NFTOffChainMetaType { get; set; }
        public string JSONMetaDataURL { get; set; }
        /// <summary>The metadata document itself, when there is no URL to it yet.</summary>
        public string JSONMetaData { get; set; }
        public List<string> Tags { get; set; }
        public int? RoyaltyPercentage { get; set; }
        public bool? IsForSale { get; set; }
        public DateTime? SaleStartDate { get; set; }
        public DateTime? SaleEndDate { get; set; }
        public string NFTStandardType { get; set; }
        public string MintedByAvatarId { get; set; } //Wizards can specify another avatar to mint on behalf of.
        public string SendToAddressAfterMinting { get; set; } //optionally send to this wallet after it has been minted.
        public string SendToAvatarAfterMintingId { get; set; } //If you want to send to an avatar at least one of these 3 fields needs to be specefied.
        public string SendToAvatarAfterMintingUsername { get; set; } //If you want to send to an avatar at least one of these 3 fields needs to be specefied.
        public string SendToAvatarAfterMintingEmail { get; set; } //If you want to send to an avatar at least one of these 3 fields needs to be specefied.
        public bool WaitTillNFTMinted { get; set; } = true;
        public int WaitForNFTToMintInSeconds { get; set; } = 180;
        public int AttemptToMintEveryXSeconds { get; set; } = 1;
        public bool WaitTillNFTVerified { get; set; } = true;
        public int WaitForNFTToVerifyInSeconds { get; set; } = 180;
        public int AttemptToVerifyEveryXSeconds { get; set; } = 1;
        public bool WaitTillNFTSent { get; set; } = true;
        public int WaitForNFTToSendInSeconds { get; set; } = 180;
        public int AttemptToSendEveryXSeconds { get; set; } = 1;
        // DISABLED: see MintWeb3NFTRequest / SolanaService.cs — SPL Token SetAuthority 0x4 OwnerMismatch.
        // public bool? RevokeTokenAuthorities { get; set; }
        public bool? FreezeMetadata { get; set; }
        /// <summary>Solana: mint as a compressed NFT. Omit for the default (compressed once the node has a tree).</summary>
        public bool? Compressed { get; set; }
        /// <summary>Send the same value again to finish an unconfirmed compressed mint without minting twice.</summary>
        public string IdempotencyKey { get; set; }
    }
}
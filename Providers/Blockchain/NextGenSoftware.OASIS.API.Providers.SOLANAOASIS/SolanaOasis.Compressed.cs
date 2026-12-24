using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;

public partial class SolanaOASIS
{
    private static readonly HttpClient DasHttp = new() { Timeout = TimeSpan.FromSeconds(30) };

    private static SolanaOASISSettings CompressionSettings() =>
        OASISDNAManager.OASISDNA?.OASIS?.StorageProviders?.SolanaOASIS;

    private async Task<OASISResult<IWeb3NFTTransactionResponse>> MintCompressedNFTAsync(IMintWeb3NFTRequest request)
    {
        var service = new CompressedMintService(new SolanaMintRpc(_rpcClient), _oasisSolanaAccount, CompressionSettings);
        var minted = await service.MintAsync(request);
        if (minted.IsError)
            return new OASISResult<IWeb3NFTTransactionResponse> { IsError = true, ErrorCode = minted.ErrorCode, Message = minted.Message };

        var mint = minted.Result;
        var response = new Web3NFTTransactionResponse
        {
            TransactionResult = mint.Signature,
            // Minted straight to the recipient, so the manager must not send it again.
            SendNFTTransactionResult = string.IsNullOrWhiteSpace(request.SendToAddressAfterMinting) ? null : mint.Signature,
            Web3NFT = new Web3NFT
            {
                NFTTokenAddress = mint.AssetId,
                MintTransactionHash = mint.Signature,
                OASISMintWalletAddress = _oasisSolanaAccount.PublicKey,
                JSONMetaDataURL = request.JSONMetaDataURL,
                Symbol = request.Symbol,
                MetaData = new Dictionary<string, string>
                {
                    ["Solana.Compressed"] = "true",
                    ["Solana.MerkleTree"] = mint.MerkleTree,
                    ["Solana.LeafIndex"] = mint.LeafIndex.ToString()
                }
            }
        };
        return new OASISResult<IWeb3NFTTransactionResponse>(response)
        {
            IsSaved = true,
            IsWarning = mint.Warning != null,
            Message = mint.Warning
        };
    }

    /// <summary>A compressed NFT has no account of its own, so it is read from the DAS API. NFT data this node
    /// minted is in its holons; this is for reading the chain's view.</summary>
    private static async Task<OASISResult<IWeb3NFT>> LoadCompressedNFTAsync(string assetId, string dasUrl)
    {
        var asset = await new DasClient(DasHttp, dasUrl).GetAssetAsync(assetId);
        if (!asset.Compressed)
            return new OASISResult<IWeb3NFT> { IsError = true, Message = $"{assetId} is not a compressed NFT and has no token metadata account." };

        return new OASISResult<IWeb3NFT>(new Web3NFT
        {
            NFTTokenAddress = asset.Id,
            Title = asset.Name,
            Symbol = asset.Symbol,
            JSONMetaDataURL = asset.JsonUri,
            SellerFeeBasisPoints = asset.SellerFeeBasisPoints,
            OnChainProvider = new EnumValue<ProviderType>(Core.Enums.ProviderType.SolanaOASIS),
            MetaData = new Dictionary<string, string>
            {
                ["Solana.Compressed"] = "true",
                ["Solana.MerkleTree"] = asset.MerkleTree,
                ["Solana.LeafIndex"] = asset.LeafIndex.ToString(),
                ["Solana.Owner"] = asset.Owner
            }
        }) { IsLoaded = true };
    }
}

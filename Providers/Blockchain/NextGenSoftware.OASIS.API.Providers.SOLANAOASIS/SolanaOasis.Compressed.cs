using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Solnet.Wallet;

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

    /// <summary>A compressed NFT's address has no account. Only asked when compression is set up in the DNA, so
    /// token NFTs on other nodes are handled exactly as before.</summary>
    private async Task<bool> IsCompressedNftAsync(string address)
    {
        var settings = CompressionSettings();
        if (string.IsNullOrWhiteSpace(settings?.MerkleTree) && string.IsNullOrWhiteSpace(settings?.DasRpcUrl))
            return false;
        if (string.IsNullOrWhiteSpace(address) || !PublicKey.IsValid(address))
            return false;
        if (await new SolanaMintRpc(_rpcClient).AccountExistsAsync(new PublicKey(address)))
            return false;
        if (string.IsNullOrWhiteSpace(settings.DasRpcUrl))
            throw new InvalidOperationException($"{address} has no account, so it can only be a compressed NFT, and SOLANAOASIS DasRpcUrl must be set in the DNA to transfer or burn one. Nothing was sent.");
        return true;
    }

    private CompressedLeafService CompressedLeaves() => new(new SolanaMintRpc(_rpcClient),
        new DasClient(DasHttp, CompressionSettings().DasRpcUrl), CompressionSettings);

    /// <summary>The same sender and signer checks as a token NFT transfer.</summary>
    private async Task<OASISResult<IWeb3NFTTransactionResponse>> TransferCompressedNFTAsync(SendWeb3NFTRequest request, string assetId)
    {
        if (request.Amount != 1) throw new ArgumentException("An NFT transfer must send exactly one token.");
        var sender = new PublicKey(request.FromWalletAddress);
        var recipient = new PublicKey(request.ToWalletAddress);
        if (sender.KeyBytes.Length != 32 || recipient.KeyBytes.Length != 32) throw new ArgumentException("Valid native transfer addresses are required.");
        var signer = Infrastructure.SolanaSigningIdentity.ResolveNftOwner(request.OwnerPrivateKey,
            string.IsNullOrWhiteSpace(request.OwnerPublicKey) ? sender.Key : request.OwnerPublicKey, request.OwnerSeedPhrase, _oasisSolanaAccount);
        if (signer.PublicKey.Key != sender.Key) throw new ArgumentException("NFT transfer signer does not match sender.");

        return LeafResponse(await CompressedLeaves().TransferAsync(assetId, signer, recipient));
    }

    /// <summary>The same owner check as a token NFT burn.</summary>
    private async Task<OASISResult<IWeb3NFTTransactionResponse>> BurnCompressedNFTAsync(IBurnWeb3NFTRequest request)
    {
        var signer = Infrastructure.SolanaSigningIdentity.ResolveNftOwner(request.OwnerPrivateKey,
            request.OwnerPublicKey, request.OwnerSeedPhrase, _oasisSolanaAccount);

        return LeafResponse(await CompressedLeaves().BurnAsync(request.NFTTokenAddress, signer));
    }

    private static OASISResult<IWeb3NFTTransactionResponse> LeafResponse(OASISResult<string> sent) =>
        sent.IsError
            ? new OASISResult<IWeb3NFTTransactionResponse> { IsError = true, ErrorCode = sent.ErrorCode, Message = sent.Message }
            : new OASISResult<IWeb3NFTTransactionResponse>(new Web3NFTTransactionResponse { TransactionResult = sent.Result }) { IsSaved = true };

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

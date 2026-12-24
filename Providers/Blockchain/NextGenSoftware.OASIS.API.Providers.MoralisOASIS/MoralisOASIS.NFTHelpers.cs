using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Avatar;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
// using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Request; // Removed - use Requests (plural) instead
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.MoralisOASIS
{
    public partial class MoralisOASIS
    {
        public OASISResult<IWeb3NFTTransactionResponse> MintNFT(IMintWeb3NFTRequest request)
        {
            return MintNFTAsync(request).Result;
        }

        public OASISResult<IWeb3NFTTransactionResponse> BurnNFT(IBurnWeb3NFTRequest request)
        {
            return BurnNFTAsync(request).Result;
        }

        /// <summary>ERC721Burnable burn(tokenId) signed with OwnerPrivateKey on the chain behind <see cref="RpcUrl"/>.</summary>
        public Task<OASISResult<IWeb3NFTTransactionResponse>> BurnNFTAsync(IBurnWeb3NFTRequest request)
            => BurnErc721Async(request);

        public OASISResult<IWeb3NFT> LoadOnChainNFTData(string nftTokenAddress)
        {
            return LoadOnChainNFTDataAsync(nftTokenAddress).Result;
        }

        public async Task<OASISResult<IWeb3NFT>> LoadOnChainNFTDataAsync(string nftTokenAddress)
        {
            try
            {
                // REAL Moralis Web3 Data API endpoint: GET /nft/{address}/metadata?chain={chain}
                // Gets NFT metadata for a contract address
                var response = await _httpClient.GetAsync($"{_baseUrl}/nft/{Uri.EscapeDataString(nftTokenAddress)}/metadata?chain={_chain}");
                if (response.IsSuccessStatusCode)
                {
                    var jsonResponse = await response.Content.ReadAsStringAsync();
                    var nftData = JsonSerializer.Deserialize<JsonElement>(jsonResponse);
                    
                    // Parse Moralis NFT response to OASIS NFT format
                    // Moralis returns: { "name": "...", "symbol": "...", "token_uri": "...", ... }
                    // Convert to IWeb3NFT object
                    var web3NFT = new Web3NFT
                    {
                        NFTTokenAddress = nftTokenAddress,
                        Title = nftData.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null,
                        Symbol = nftData.TryGetProperty("symbol", out var symbolProp) ? symbolProp.GetString() : null,
                        JSONMetaDataURL = nftData.TryGetProperty("token_uri", out var uriProp) ? uriProp.GetString() : null
                    };
                    
                    return new OASISResult<IWeb3NFT>(web3NFT) { Message = "NFT metadata loaded from Moralis Web3 Data API successfully." };
                }
                var failed = new OASISResult<IWeb3NFT>(null);
                OASISErrorHandling.HandleError(ref failed, $"Moralis NFT metadata for {nftTokenAddress} on {_chain} returned HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                return failed;
            }
            catch (Exception ex)
            {
                var result = new OASISResult<IWeb3NFT>(null);
                OASISErrorHandling.HandleError(ref result, $"Error loading NFT data: {ex.Message}", ex);
                return result;
            }
        }


        /// <summary>
        /// Load avatar data from Moralis Web3 API
        /// </summary>
        private async Task<string> LoadAvatarFromMoralisAsync(string avatarId, int version = 0)
        {
            try
            {
                // Query Moralis Web3 API for avatar data
                var request = new
                {
                    address = GetOASISContractAddress(),
                    function_name = "getAvatar",
                    abi = GetOASISContractABI(),
                    @params = new
                    {
                        avatarId = avatarId,
                        version = version
                    }
                };

                // REAL Moralis REST API endpoint: POST /{address}/function
                var response = await _httpClient.PostAsync($"{_baseUrl}/{Uri.EscapeDataString(GetOASISContractAddress())}/function",
                    new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json"));

                if (response.IsSuccessStatusCode)
                {
                    var content = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<MoralisApiResult>(content);
                    return result?.result;
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading avatar from Moralis: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Save avatar data using Moralis IPFS API for decentralized storage
        /// REAL Moralis IPFS API endpoint: POST /ipfs/uploadFolder
        /// Documentation: https://docs.moralis.com/web3-data-api/evm/reference/upload-folder-to-ipfs
        /// </summary>
        private async Task<string> SaveAvatarToMoralisAsync(IAvatar avatar)
        {
            try
            {
                // IPFS content is public and permanent: upload the avatar's storage record, never the avatar itself.
                var avatarJson = JsonSerializer.Serialize(AvatarStorageRecord.From(avatar), new JsonSerializerOptions
                {
                    WriteIndented = false,
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
                });

                // REAL Moralis IPFS API: POST /ipfs/uploadFolder
                // Request body format: { "path": "string", "content": "base64_encoded_content" }
                // For single file, we create a folder structure
                var avatarBytes = Encoding.UTF8.GetBytes(avatarJson);
                var base64Content = Convert.ToBase64String(avatarBytes);
                
                var requestBody = new
                {
                    path = $"avatar_{avatar.Id}.json",
                    content = base64Content
                };

                var jsonContent = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");
                var response = await _httpClient.PostAsync($"{_baseUrl}/ipfs/uploadFolder", jsonContent);

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<JsonElement>(responseContent);
                    // Moralis IPFS returns: { "path": "ipfs://..." }
                    if (result.TryGetProperty("path", out var path))
                    {
                        return path.GetString();
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving avatar to Moralis IPFS: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Load holon data from Moralis Web3 API
        /// </summary>
        private async Task<string> LoadHolonFromMoralisAsync(string holonId, int version = 0)
        {
            try
            {
                var request = new
                {
                    address = GetOASISContractAddress(),
                    function_name = "getHolon",
                    abi = GetOASISContractABI(),
                    @params = new
                    {
                        holonId = holonId,
                        version = version
                    }
                };

                // REAL Moralis REST API endpoint: POST /{address}/function
                var response = await _httpClient.PostAsync($"{_baseUrl}/{Uri.EscapeDataString(GetOASISContractAddress())}/function",
                    new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json"));

                if (response.IsSuccessStatusCode)
                {
                    var content = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<MoralisApiResult>(content);
                    return result?.result;
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading holon from Moralis: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Save holon data to Moralis Web3 API
        /// </summary>
        private async Task<string> SaveHolonToMoralisAsync(IHolon holon)
        {
            try
            {
                // Serialize holon to JSON
                var holonJson = JsonSerializer.Serialize(holon, new JsonSerializerOptions
                {
                    WriteIndented = false,
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
                });

                // REAL Moralis IPFS API: POST /ipfs/uploadFolder
                // Request body format: { "path": "string", "content": "base64_encoded_content" }
                var holonBytes = Encoding.UTF8.GetBytes(holonJson);
                var base64Content = Convert.ToBase64String(holonBytes);
                
                var requestBody = new
                {
                    path = $"holon_{holon.Id}.json",
                    content = base64Content
                };

                var jsonContent = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");
                var response = await _httpClient.PostAsync($"{_baseUrl}/ipfs/uploadFolder", jsonContent);

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<JsonElement>(responseContent);
                    // Moralis IPFS returns: { "path": "ipfs://..." }
                    if (result.TryGetProperty("path", out var path))
                    {
                        return path.GetString();
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving holon to Moralis IPFS: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Get OASIS smart contract address
        /// </summary>
        private string GetOASISContractAddress()
        {
            // This would be the deployed OASIS smart contract address
            return "0x1234567890abcdef1234567890abcdef12345678";
        }

        /// <summary>
        /// Get OASIS smart contract ABI
        /// </summary>
        private string GetOASISContractABI()
        {
            // This would be the OASIS smart contract ABI
            return @"[
                {
                    ""inputs"": [
                        {""name"": ""avatarId"", ""type"": ""string""},
                        {""name"": ""version"", ""type"": ""uint256""}
                    ],
                    ""name"": ""getAvatar"",
                    ""outputs"": [
                        {""name"": """", ""type"": ""string""}
                    ],
                    ""stateMutability"": ""view"",
                    ""type"": ""function""
                },
                {
                    ""inputs"": [
                        {""name"": ""avatarId"", ""type"": ""string""},
                        {""name"": ""avatarData"", ""type"": ""string""}
                    ],
                    ""name"": ""saveAvatar"",
                    ""outputs"": [
                        {""name"": """", ""type"": ""string""}
                    ],
                    ""stateMutability"": ""nonpayable"",
                    ""type"": ""function""
                }
            ]";
        }

    // NFT-specific lock/unlock methods
    private const string UnsupportedReason = "The Moralis API is read-only, and no minting or custody contract is configured. SendNFT and BurnNFT are signed with the owner's key.";

    private static OASISResult<T> Unsupported<T>(string operation) => UnsupportedProviderOperation.Refuse<T>(nameof(MoralisOASIS), operation, UnsupportedReason);

    private static OASISResult<BridgeTransactionResponse> UnsupportedBridge(string operation) => UnsupportedProviderOperation.RefuseBridge(nameof(MoralisOASIS), operation, UnsupportedReason);

    public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("lock an NFT");

    public Task<OASISResult<IWeb3NFTTransactionResponse>> LockNFTAsync(ILockWeb3NFTRequest request) => Task.FromResult(LockNFT(request));

    public OASISResult<IWeb3NFTTransactionResponse> UnlockNFT(IUnlockWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("unlock an NFT");

    public Task<OASISResult<IWeb3NFTTransactionResponse>> UnlockNFTAsync(IUnlockWeb3NFTRequest request) => Task.FromResult(UnlockNFT(request));

    // NFT Bridge Methods
    public Task<OASISResult<BridgeTransactionResponse>> WithdrawNFTAsync(string nftTokenAddress, string tokenId, string senderAccountAddress, string senderPrivateKey) => Task.FromResult(UnsupportedBridge("withdraw an NFT"));

    public Task<OASISResult<BridgeTransactionResponse>> DepositNFTAsync(string nftTokenAddress, string tokenId, string receiverAccountAddress, string sourceTransactionHash = null) => Task.FromResult(UnsupportedBridge("deposit an NFT"));

        /// <summary>
        /// Creates a deterministic GUID from input string using SHA-256 hash
        /// </summary>


    }
}

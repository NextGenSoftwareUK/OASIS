using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.Json;
using System.Linq;
using System.Numerics;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using static NextGenSoftware.Utilities.KeyHelper;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using System.Net.Http;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS
{
    public partial class ChainLinkOASIS
    {
        public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        {
            return SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, token).Result;
        }

        public OASISResult<ITransactionResponse> SendTransactionByDefaultWallet(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        {
            return SendTransactionByDefaultWalletAsync(fromAvatarId, toAvatarId, amount).Result;
        }

        public Task<OASISResult<ITransactionResponse>> SendTransactionByDefaultWalletAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount) => ViaEvm(e => e.SendTransactionByDefaultWalletAsync(fromAvatarId, toAvatarId, amount));


        public OASISResult<IWeb3NFTTransactionResponse> SendNFT(ISendWeb3NFTRequest request)
        {
            return SendNFTAsync(request).Result;
        }

        public Task<OASISResult<IWeb3NFTTransactionResponse>> SendNFTAsync(ISendWeb3NFTRequest request) => ViaEvm(e => e.SendNFTAsync(request));


        /// <summary>
        /// Load avatar data from ChainLink oracle
        /// </summary>
        private async Task<string> LoadAvatarFromChainLinkAsync(string avatarId, int version = 0)
        {
            try
            {
                // Query ChainLink oracle for avatar data
                var oracleRequest = new
                {
                    jobId = GetOASISJobId(),
                    data = new
                    {
                        avatarId = avatarId,
                        version = version,
                        dataType = "avatar"
                    }
                };

                var response = await _httpClient.PostAsync("/v2/requests",
                    new StringContent(JsonSerializer.Serialize(oracleRequest), Encoding.UTF8, "application/json"));

                if (response.IsSuccessStatusCode)
                {
                    var content = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<ChainLinkOracleResult>(content);
                    return result?.data?.result;
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading avatar from ChainLink oracle: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Load holon data from ChainLink oracle
        /// </summary>
        private async Task<string> LoadHolonFromChainLinkAsync(string holonId, int version = 0)
        {
            try
            {
                var oracleRequest = new
                {
                    jobId = GetOASISJobId(),
                    data = new
                    {
                        holonId = holonId,
                        version = version,
                        dataType = "holon"
                    }
                };

                var response = await _httpClient.PostAsync("/v2/requests",
                    new StringContent(JsonSerializer.Serialize(oracleRequest), Encoding.UTF8, "application/json"));

                if (response.IsSuccessStatusCode)
                {
                    var content = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<ChainLinkOracleResult>(content);
                    return result?.data?.result;
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading holon from ChainLink oracle: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Save holon data to ChainLink oracle
        /// </summary>
        private async Task<string> SaveHolonToChainLinkAsync(IHolon holon)
        {
            try
            {
                var holonJson = JsonSerializer.Serialize(holon, new JsonSerializerOptions
                {
                    WriteIndented = false,
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
                });

                var oracleRequest = new
                {
                    jobId = GetOASISJobId(),
                    data = new
                    {
                        holonId = holon.Id.ToString(),
                        dataType = "holon",
                        data = holonJson,
                        action = "save"
                    }
                };

                var response = await _httpClient.PostAsync("/v2/requests",
                    new StringContent(JsonSerializer.Serialize(oracleRequest), Encoding.UTF8, "application/json"));

                if (response.IsSuccessStatusCode)
                {
                    var content = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<ChainLinkOracleResult>(content);
                    return result?.data?.requestId;
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving holon to ChainLink oracle: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Get OASIS ChainLink job ID
        /// </summary>
        private string GetOASISJobId()
        {
            // This would be the ChainLink job ID for OASIS data storage
            return "0x1234567890abcdef1234567890abcdef12345678";
        }

        /// <summary>
        /// Get ChainLink oracle address
        /// </summary>
        private string GetChainLinkOracleAddress()
        {
            // This would be the ChainLink oracle contract address
            return "0x1234567890abcdef1234567890abcdef12345678";
        }

        private async Task<IAvatarDetail> LoadAvatarDetailFromChainLinkAsync(string key)
        {
            await Task.CompletedTask;
            return null;
        }

        private async Task<IEnumerable<IAvatar>> LoadAllAvatarsFromChainLinkAsync()
        {
            await Task.CompletedTask;
            return Array.Empty<IAvatar>();
        }

        private async Task<IEnumerable<IAvatarDetail>> LoadAllAvatarDetailsFromChainLinkAsync()
        {
            await Task.CompletedTask;
            return Array.Empty<IAvatarDetail>();
        }

        private async Task<bool> SaveAvatarDetailToChainLinkAsync(IAvatarDetail avatarDetail)
        {
            await Task.CompletedTask;
            return false;
        }

        private async Task<bool> DeleteAvatarFromChainLinkAsync(string key)
        {
            await Task.CompletedTask;
            return false;
        }

        private async Task<IEnumerable<IHolon>> LoadHolonsForParentFromChainLinkAsync(string parentKey, string type)
        {
            await Task.CompletedTask;
            return Array.Empty<IHolon>();
        }


    public class ChainLinkOracleResult
    {
        public ChainLinkOracleData data { get; set; }
    }

    public class ChainLinkOracleData
    {
        public string result { get; set; }
        public string requestId { get; set; }
        public string jobId { get; set; }
    }


    // NFT-specific lock/unlock methods
    public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request)

    {
        return LockNFTAsync(request).Result;
    }

        public Task<OASISResult<IWeb3NFTTransactionResponse>> LockNFTAsync(ILockWeb3NFTRequest request) => ViaEvm(e => e.LockNFTAsync(request));

    public OASISResult<IWeb3NFTTransactionResponse> UnlockNFT(IUnlockWeb3NFTRequest request)
    {
        return UnlockNFTAsync(request).Result;
    }

        public Task<OASISResult<IWeb3NFTTransactionResponse>> UnlockNFTAsync(IUnlockWeb3NFTRequest request) => ViaEvm(e => e.UnlockNFTAsync(request));

    // NFT Bridge Methods
        public Task<OASISResult<BridgeTransactionResponse>> WithdrawNFTAsync(string nftTokenAddress, string tokenId, string senderAccountAddress, string senderPrivateKey) => ViaEvm(e => e.WithdrawNFTAsync(nftTokenAddress, tokenId, senderAccountAddress, senderPrivateKey));
    }
}

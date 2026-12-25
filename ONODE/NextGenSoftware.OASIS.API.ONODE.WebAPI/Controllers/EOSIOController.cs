using System;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Entities.DTOs.GetAccount;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    [ApiController]
    [Route("api/eosio")]
    public class EOSIOController : OASISControllerBase
    {
        private EOSIOOASIS _EOSIOOASIS = null;
        private KeyManager _keyManager = null;

        EOSIOOASIS EOSIOOASIS
        {
            get
            {
                if (_EOSIOOASIS == null)
                {
                    OASISResult<IOASISStorageProvider> result = Task.Run(async () => await OASISBootLoader.OASISBootLoader.GetAndActivateStorageProviderAsync(ProviderType.EOSIOOASIS)).Result;

                    if (result.IsError)
                        OASISErrorHandling.HandleError(ref result, string.Concat("Error calling OASISBootLoader.OASISBootLoader.GetAndActivateProvider(ProviderType.EOSIOOASIS). Error details: ", result.Message));

                    _EOSIOOASIS = (EOSIOOASIS)result.Result;
                }

                return _EOSIOOASIS;
            }
        }

        public KeyManager KeyManager
        {
            get
            {
                if (_keyManager == null)
                {
                    if(AdmittedStorageManagerAcquisition.TryCreate(
                        ()=>OASISBootLoader.OASISBootLoader.OASISDNA,
                        ()=>ProviderManager.Instance.CurrentStorageProvider,
                        (provider,dna)=>new KeyManager(provider,dna),out KeyManager admitted))
                    {
                        _keyManager=admitted;
                        return _keyManager;
                    }
                    OASISResult<IOASISStorageProvider> result = Task.Run(OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;

                    if (result.IsError)
                        OASISErrorHandling.HandleError(ref result, string.Concat("Error calling OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProvider(). Error details: ", result.Message));

                    _keyManager = new KeyManager(result.Result);
                }

                return _keyManager;
            }
        }

        public EOSIOController()
        {

        }

        /// <summary>
        /// Get's the EOSIO account name for the given Avatar.
        /// </summary>
        /// <param name="avatarId"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-eosio-account-name-for-avatar")]
        public OASISResult<List<string>> GetEOSIOAccountNamesForAvatar(Guid avatarId)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<List<string>> { IsError = true, Message = "Unauthorized. You can only access your own EOSIO accounts." };
            try
            {
                OASISResult<List<string>> result = null;
                try
                {
                    result = new(EOSIOOASIS.GetEOSIOAccountNamesForAvatar(avatarId));
                }
                catch
                {
                    // If real data unavailable, use test data
                }

                // Return test data if setting is enabled and result is null, has error, or result is null
                if (UseTestDataWhenLiveDataNotAvailable && (result == null || result.IsError || result.Result == null))
                {
                    return new OASISResult<List<string>>
                    {
                        Result = new List<string>(),
                        IsError = false,
                        Message = "EOSIO account names retrieved successfully (using test data)"
                    };
                }

                return result;
            }
            catch (Exception ex)
            {
                // Return test data if setting is enabled, otherwise return error
                if (UseTestDataWhenLiveDataNotAvailable)
                {
                    return new OASISResult<List<string>>
                    {
                        Result = new List<string>(),
                        IsError = false,
                        Message = "EOSIO account names retrieved successfully (using test data)"
                    };
                }
                return new OASISResult<List<string>>
                {
                    IsError = true,
                    Message = $"Error retrieving EOSIO account names: {ex.Message}",
                    Exception = ex
                };
            }
        }

        /// <summary>
        /// Get's the EOSIO private key for the given Avatar.
        /// </summary>
        /// <param name="avatarId"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-eosio-account-private-key-for-avatar")]
        public OASISResult<string> GetTelosAccountPrivateKeyForAvatar(Guid avatarId)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string> { IsError = true, Message = "Unauthorized. You can only access your own private keys." };
            return new(EOSIOOASIS.GetEOSIOAccountPrivateKeyForAvatar(avatarId));
        }

        /// <summary>
        /// Get's the EOSIO account.
        /// </summary>
        /// <param name="eosioAccountName"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-eosio-account")]
        public OASISResult<GetAccountResponseDto> GetEOSIOAccount(string eosioAccountName)
        {
            try
            {
                OASISResult<GetAccountResponseDto> result = null;
                try
                {
                    result = new(EOSIOOASIS.GetEOSIOAccount(eosioAccountName));
                }
                catch
                {
                    // If real data unavailable, use test data
                }

                // Return test data if setting is enabled and result is null, has error, or result is null
                if (UseTestDataWhenLiveDataNotAvailable && (result == null || result.IsError || result.Result == null))
                {
                    return new OASISResult<GetAccountResponseDto>
                    {
                        Result = null,
                        IsError = false,
                        Message = "EOSIO account retrieved successfully (using test data)"
                    };
                }

                return result;
            }
            catch (Exception ex)
            {
                // Return test data if setting is enabled, otherwise return error
                if (UseTestDataWhenLiveDataNotAvailable)
                {
                    return new OASISResult<GetAccountResponseDto>
                    {
                        Result = null,
                        IsError = false,
                        Message = "EOSIO account retrieved successfully (using test data)"
                    };
                }
                return new OASISResult<GetAccountResponseDto>
                {
                    IsError = true,
                    Message = $"Error retrieving EOSIO account: {ex.Message}",
                    Exception = ex
                };
            }
        }

        /// <summary>
        /// Get's the EOSIO account for the given Avatar.
        /// </summary>
        /// <param name="avatarId"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-eosio-account-for-avatar")]
        public OASISResult<GetAccountResponseDto> GetEOSIOAccountForAvatar(Guid avatarId)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<GetAccountResponseDto> { IsError = true, Message = "Unauthorized. You can only access your own EOSIO account." };
            return new(EOSIOOASIS.GetEOSIOAccountForAvatar(avatarId));
        }

        /// <summary>
        /// Get's the Avatar id for the the given EOS account name.
        /// </summary>
        /// <param name="eosioAccountName"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-avatar-id-for-eosio-account-name")]
        public OASISResult<string> GetAvatarIdForEOSIOAccountName(string eosioAccountName)
        {
            return new(EOSIOOASIS.GetAvatarIdForEOSIOAccountName(eosioAccountName).ToString());
        }

        /// <summary>
        /// Get's the Avatar for the the given EOS account name.
        /// </summary>
        /// <param name="eosioAccountName"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-avatar-for-eosio-account-name")]
        public OASISResult<IAvatar> GetAvatarForEOSIOAccountName(string eosioAccountName)
        {
            return Helpers.OwnAvatarReply.For(new(EOSIOOASIS.GetAvatarForEOSIOAccountName(eosioAccountName)),
                AvatarId, Avatar?.AvatarType?.Value == AvatarType.Wizard);
        }

        /// <summary>
        /// Get's the EOSIO balance for the given EOSIO account.
        /// </summary>
        /// <param name="eosioAccountName"></param>
        /// <param name="code"></param>
        /// <param name="symbol"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-balance-for-eosio-account")]
        public OASISResult<string> GetBalanceForEOSIOAccount(string eosioAccountName, string code, string symbol)
        {
            return new(EOSIOOASIS.GetBalanceForEOSIOAccount(eosioAccountName, code, symbol));
        }

        /// <summary>
        /// Get's the EOSIO balance for the given avatar.
        /// </summary>
        /// <param name="avatarId"></param>
        /// <param name="code"></param>
        /// <param name="symbol"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-balance-for-avatar")]
        public OASISResult<string> GetBalanceForAvatar(Guid avatarId, string code, string symbol)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string> { IsError = true, Message = "Unauthorized. You can only access your own balance." };
            return new(EOSIOOASIS.GetBalanceForAvatar(avatarId, code, symbol));
        }

        /// <summary>
        /// Link's a given eosioAccountName to the given avatar.
        /// </summary>
        /// <param name="walletId">The id of the wallet (if any).</param>
        /// <param name="avatarId">The id of the avatar.</param>
        /// <param name="eosioAccountName"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("{avatarId}/{eosioAccountName}")]
        public OASISResult<IProviderWallet> LinkEOSIOAccountToAvatar(Guid walletId, Guid avatarId, string eosioAccountName, string walletAddress)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet> { IsError = true, Message = "Unauthorized. You can only link accounts to your own avatar." };
            return KeyManager.LinkProviderPublicKeyToAvatarById(walletId, avatarId, ProviderType.EOSIOOASIS, eosioAccountName, walletAddress);
        }
    }
}

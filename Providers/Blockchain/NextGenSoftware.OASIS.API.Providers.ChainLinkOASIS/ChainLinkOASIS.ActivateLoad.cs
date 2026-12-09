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
        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            // With a storage contract configured, activation follows the shared EVM storage.
            if (_store != null)
            {
                var stored = await _store.ActivateProviderAsync();
                IsProviderActivated = _store.IsProviderActivated;
                return stored;
            }

            var response = new OASISResult<bool>();
            try
            {
                // Initialize ChainLink connection with Web3 client (EVM-compatible)
                if (!string.IsNullOrEmpty(_rpcEndpoint))
                {
                    _web3Client = new Web3(_rpcEndpoint);
                    if (!string.IsNullOrEmpty(_chainId))
                    {
                        var chainIdBigInt = BigInteger.Parse(_chainId.Replace("0x", ""), System.Globalization.NumberStyles.HexNumber);
                        // If we have a private key, we can create an account
                        // For now, just initialize the client
                    }
                }
                _isActivated = true;
                IsProviderActivated = true;
                response.Result = true;
                response.Message = "ChainLink provider activated successfully";
            }
            catch (Exception ex)
            {
                response.Exception = ex;
                OASISErrorHandling.HandleError(ref response, $"Error activating ChainLink provider: {ex.Message}");
            }
            return response;
        }

        public override OASISResult<bool> ActivateProvider()
        {
            return ActivateProviderAsync().Result;
        }

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            // With a storage contract configured, activation follows the shared EVM storage.
            if (_store != null)
            {
                var stored = await _store.DeActivateProviderAsync();
                IsProviderActivated = _store.IsProviderActivated;
                return stored;
            }

            var response = new OASISResult<bool>();
            try
            {
                // Cleanup ChainLink connection
                response.Result = true;
                response.Message = "ChainLink provider deactivated successfully";
            }
            catch (Exception ex)
            {
                response.Exception = ex;
                OASISErrorHandling.HandleError(ref response, $"Error deactivating ChainLink provider: {ex.Message}");
            }
            return response;
        }

        public override OASISResult<bool> DeActivateProvider()
        {
            return DeActivateProviderAsync().Result;
        }

        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0) { if (_store != null) return await _store.LoadAvatarAsync(id, version); await Task.CompletedTask; return NoRecordStore<IAvatar>(); }

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => _store != null ? _store.LoadAvatar(id, version) : NoRecordStore<IAvatar>();

        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0) { if (_store != null) return await _store.LoadAvatarByProviderKeyAsync(providerKey, version); await Task.CompletedTask; return NoRecordStore<IAvatar>(); }

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => _store != null ? _store.LoadAvatarByProviderKey(providerKey, version) : NoRecordStore<IAvatar>();

        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0) { if (_store != null) return await _store.LoadAvatarByEmailAsync(avatarEmail, version); await Task.CompletedTask; return NoRecordStore<IAvatar>(); }

        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => _store != null ? _store.LoadAvatarByEmail(avatarEmail, version) : NoRecordStore<IAvatar>();

        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0) { if (_store != null) return await _store.LoadAvatarByUsernameAsync(avatarUsername, version); await Task.CompletedTask; return NoRecordStore<IAvatar>(); }

        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0) => _store != null ? _store.LoadAvatarByUsername(avatarUsername, version) : NoRecordStore<IAvatar>();

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0) { if (_store != null) return await _store.LoadAvatarDetailAsync(id, version); await Task.CompletedTask; return NoRecordStore<IAvatarDetail>(); }

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => _store != null ? _store.LoadAvatarDetail(id, version) : NoRecordStore<IAvatarDetail>();

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0) { if (_store != null) return await _store.LoadAvatarDetailByEmailAsync(avatarEmail, version); await Task.CompletedTask; return NoRecordStore<IAvatarDetail>(); }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0) => _store != null ? _store.LoadAvatarDetailByEmail(avatarEmail, version) : NoRecordStore<IAvatarDetail>();

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0) { if (_store != null) return await _store.LoadAvatarDetailByUsernameAsync(avatarUsername, version); await Task.CompletedTask; return NoRecordStore<IAvatarDetail>(); }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0) => _store != null ? _store.LoadAvatarDetailByUsername(avatarUsername, version) : NoRecordStore<IAvatarDetail>();

        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0) { if (_store != null) return await _store.LoadAllAvatarsAsync(version); await Task.CompletedTask; return NoRecordStore<IEnumerable<IAvatar>>(); }

        // Nearby lookups read the avatars/holons held on the shared EVM storage, filtered by their Latitude/Longitude metadata.
        public NextGenSoftware.OASIS.Common.OASISResult<System.Collections.Generic.IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
        {
            if (_store != null) return _store.GetAvatarsNearMe(geoLat, geoLong, radiusInMeters);
            var result = new NextGenSoftware.OASIS.Common.OASISResult<System.Collections.Generic.IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IAvatar>>();
            NextGenSoftware.OASIS.Common.OASISErrorHandling.HandleError(ref result, "ChainLinkOASIS has no OASIS record store configured, so there is nothing to search near a location.");
            return result;
        }

        public NextGenSoftware.OASIS.Common.OASISResult<System.Collections.Generic.IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, NextGenSoftware.OASIS.API.Core.Enums.HolonType holonType = NextGenSoftware.OASIS.API.Core.Enums.HolonType.All)
        {
            if (_store != null) return _store.GetHolonsNearMe(geoLat, geoLong, radiusInMeters, holonType);
            var result = new NextGenSoftware.OASIS.Common.OASISResult<System.Collections.Generic.IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>>();
            NextGenSoftware.OASIS.Common.OASISErrorHandling.HandleError(ref result, "ChainLinkOASIS has no OASIS record store configured, so there is nothing to search near a location.");
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => _store != null ? _store.LoadAllAvatars(version) : NoRecordStore<IEnumerable<IAvatar>>();

        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0) { if (_store != null) return await _store.LoadAllAvatarDetailsAsync(version); await Task.CompletedTask; return NoRecordStore<IEnumerable<IAvatarDetail>>(); }

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => _store != null ? _store.LoadAllAvatarDetails(version) : NoRecordStore<IEnumerable<IAvatarDetail>>();

        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar) { if (_store != null) return await _store.SaveAvatarAsync(avatar); await Task.CompletedTask; return NoRecordStore<IAvatar>(); }

        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => _store != null ? _store.SaveAvatar(avatar) : NoRecordStore<IAvatar>();

        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatarDetail) { if (_store != null) return await _store.SaveAvatarDetailAsync(avatarDetail); await Task.CompletedTask; return NoRecordStore<IAvatarDetail>(); }

        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail) => _store != null ? _store.SaveAvatarDetail(avatarDetail) : NoRecordStore<IAvatarDetail>();

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true) { if (_store != null) return await _store.DeleteAvatarAsync(id, softDelete); await Task.CompletedTask; return NoRecordStore<bool>(); }

        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => _store != null ? _store.DeleteAvatar(id, softDelete) : NoRecordStore<bool>();

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true) { if (_store != null) return await _store.DeleteAvatarAsync(providerKey, softDelete); await Task.CompletedTask; return NoRecordStore<bool>(); }

        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) => _store != null ? _store.DeleteAvatar(providerKey, softDelete) : NoRecordStore<bool>();

        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true) { if (_store != null) return await _store.DeleteAvatarByEmailAsync(avatarEmail, softDelete); await Task.CompletedTask; return NoRecordStore<bool>(); }

        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true) => _store != null ? _store.DeleteAvatarByEmail(avatarEmail, softDelete) : NoRecordStore<bool>();

        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true) { if (_store != null) return await _store.DeleteAvatarByUsernameAsync(avatarUsername, softDelete); await Task.CompletedTask; return NoRecordStore<bool>(); }

        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true) => _store != null ? _store.DeleteAvatarByUsername(avatarUsername, softDelete) : NoRecordStore<bool>();

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) { if (_store != null) return await _store.LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version); await Task.CompletedTask; return NoRecordStore<IHolon>(); }

        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _store != null ? _store.LoadHolon(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version) : NoRecordStore<IHolon>();

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) { if (_store != null) return await _store.LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version); await Task.CompletedTask; return NoRecordStore<IHolon>(); }

    }
}

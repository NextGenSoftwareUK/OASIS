using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.Holochain.HoloNET.Client.Interfaces;
using NextGenSoftware.Holochain.HoloNET.ORM.Interfaces;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using System.IO;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Repositories;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using DataHelper = NextGenSoftware.OASIS.API.Providers.HoloOASIS.Helpers.DataHelper;
using NextGenSoftware.Utilities.ExtentionMethods;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS
{
    public partial class HoloOASIS
    {
        private bool _ownsAppClient;

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            OASISResult<bool> result = new OASISResult<bool>();
            bool adminConnected = false;
            string errorMessage = "Error Occured In HoloOASIS Provider in ActivateProviderAsync method. Reason: ";

            try
            {
                if (UseLocalNode)
                {
                    if (HoloNETClientAdmin == null)
                    {
                        if (HoloNETClientAppAgent == null)
                        {
                            OASISErrorHandling.HandleError(ref result,
                                $"{errorMessage}A service-provisioned HoloOASIS session requires an app client.");
                            return result;
                        }

                        if (HoloNETClientAppAgent.State != System.Net.WebSockets.WebSocketState.Open)
                        {
                            HoloNETConnectedEventArgs appConnectResult = await HoloNETClientAppAgent.ConnectAsync();
                            if (appConnectResult == null || appConnectResult.IsError || !appConnectResult.IsConnected)
                            {
                                OASISErrorHandling.HandleError(ref result,
                                    $"{errorMessage}Error connecting the service-provisioned HoloNET app endpoint {HoloNETClientAppAgent.EndPoint?.AbsoluteUri}. Reason: {appConnectResult?.Message}");
                                return result;
                            }
                        }

                        HoloNETClientAppAgent.OnError += HoloNETClientAppAgent_OnError;
                        IsProviderActivated = true;
                        result.Result = true;
                    }
                    else
                    {
                    HoloNETClientAdmin.OnError += HoloNETClientAdmin_OnError;

                    if (HoloNETClientAdmin.State == System.Net.WebSockets.WebSocketState.Open)
                        adminConnected = true;

                    else if (!HoloNETClientAdmin.IsConnecting)
                    {
                        HoloNETConnectedEventArgs adminConnectResult = await HoloNETClientAdmin.ConnectAsync();

                        if (adminConnectResult != null && adminConnectResult.IsConnected)
                            adminConnected = true;
                        else
                            OASISErrorHandling.HandleError(ref result, $"{errorMessage}Error Occured Connecting To HoloNETClientAdmin EndPoint {HoloNETClientAdmin.EndPoint.AbsoluteUri}. Reason: {adminConnectResult.Message}");
                    }

                    if (adminConnected)
                    {
                        if (HoloNETClientAppAgent == null)
                        {
                            InstallEnableSignAttachAndConnectToHappEventArgs installedAppResult = await HoloNETClientAdmin.InstallEnableSignAttachAndConnectToHappAsync(
                                OASIS_HAPP_ID,
                                OASIS_HAPP_PATH,
                                OASIS_HAPP_ROLE_NAME,
                                CapGrantAccessType.Transferable,
                                uninstallhAppIfAlreadyInstalled: false);

                            if (installedAppResult != null && installedAppResult.IsSuccess && !installedAppResult.IsError)
                            {
                                BindAppClient(installedAppResult.HoloNETClientAppAgent);
                                _ownsAppClient = true;
                                IsProviderActivated = true;
                                result.Result = true;
                            }
                            else
                                OASISErrorHandling.HandleError(ref result, $"{errorMessage}Error Occured Calling InstallEnableSignAttachAndConnectToHappAsync On HoloNETClientAppAgent EndPoint {HoloNETClientAdmin.EndPoint.AbsoluteUri}. Reason: {installedAppResult.Message}");
                        }
                        else if (HoloNETClientAppAgent.State != System.Net.WebSockets.WebSocketState.Open)
                        {
                            HoloNETConnectedEventArgs connectedResult = await HoloNETClientAppAgent.ConnectAsync();

                            if (connectedResult != null && !connectedResult.IsError && connectedResult.IsConnected)
                            {
                                IsProviderActivated = true;
                                result.Result = true;
                            }
                            else
                                OASISErrorHandling.HandleError(ref result, $"{errorMessage}Error Occured Connecting To HoloNETClientAppAgent EndPoint {HoloNETClientAppAgent.EndPoint.AbsoluteUri}. Reason: {connectedResult.Message}");
                        }
                    }

                    if (HoloNETClientAppAgent != null)
                        HoloNETClientAppAgent.OnError += HoloNETClientAppAgent_OnError;
                    }
                }
                
                if (UseHoloNetwork && !UseLocalNode)
                {
                    OASISErrorHandling.HandleError(ref result,
                        $"{errorMessage}Direct Holo hosting activation is not configured. Supply a service-provisioned HoloNET app client or enable the local conductor connection.");
                }
            }
            catch (Exception e) 
            {
                OASISErrorHandling.HandleError(ref result, $"{errorMessage}{e}");
            }

            return result;
        }

        public override OASISResult<bool> ActivateProvider()
        {
            return ActivateProviderAsync().Result;
        }

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            OASISResult<bool> result = new OASISResult<bool>();
            HoloNETDisconnectedEventArgs holoNETClientAdminResult = null;
            HoloNETDisconnectedEventArgs holoNETClientAppAgent = null;

            try
            {
                // The admin connection owns the conductor. Close the app socket before it shuts down the process.
                if (HoloNETClientAppAgent != null && !HoloNETClientAppAgent.IsDisconnecting)
                {
                    holoNETClientAppAgent = await HoloNETClientAppAgent.DisconnectAsync();

                    if (!(holoNETClientAppAgent != null && !holoNETClientAppAgent.IsError && holoNETClientAppAgent.IsDisconnected))
                        OASISErrorHandling.HandleError(ref result, $"HoloOASIS app connection did not disconnect. {holoNETClientAppAgent?.Message}");
                }

                if (HoloNETClientAdmin != null && !HoloNETClientAdmin.IsDisconnecting)
                {
                    holoNETClientAdminResult = await HoloNETClientAdmin.DisconnectAsync();

                    if (!(holoNETClientAdminResult != null && !holoNETClientAdminResult.IsError && holoNETClientAdminResult.IsDisconnected))
                        OASISErrorHandling.HandleError(ref result, $"HoloOASIS admin connection did not disconnect. {holoNETClientAdminResult?.Message}");
                }

                if (HoloNETClientAdmin != null)
                    HoloNETClientAdmin.OnError -= HoloNETClientAdmin_OnError;
                
                if (HoloNETClientAppAgent != null)
                    HoloNETClientAppAgent.OnError -= HoloNETClientAppAgent_OnError;

                bool adminDisconnected = HoloNETClientAdmin == null ||
                    (holoNETClientAdminResult != null && holoNETClientAdminResult.IsDisconnected && !holoNETClientAdminResult.IsError);
                bool appDisconnected = HoloNETClientAppAgent == null ||
                    (holoNETClientAppAgent != null && holoNETClientAppAgent.IsDisconnected && !holoNETClientAppAgent.IsError);
                if (adminDisconnected && appDisconnected)
                {
                    IsProviderActivated = false;
                    if (_ownsAppClient)
                    {
                        var closedApp = HoloNETClientAppAgent;
                        HoloNETClientAppAgent = null;
                        _genericRepository = null;
                        _ownsAppClient = false;
                        (closedApp as IDisposable)?.Dispose();
                    }
                    result.Result = true;
                }
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, $"Error Occured In HoloOASIS Provider in DeActivateProviderAsync method. Reason: {e}");
            }

            return result;
        }

        public override OASISResult<bool> DeActivateProvider()
        {
            return DeActivateProviderAsync().Result;

            //OASISResult<bool> result = new OASISResult<bool>();
            //HoloNETDisconnectedEventArgs holoNETClientAdminResult = null;
            //HoloNETDisconnectedEventArgs holoNETClientAppAgent = null;

            //try
            //{
            //    if (HoloNETClientAdmin != null && !HoloNETClientAdmin.IsDisconnecting)
            //    {
            //        holoNETClientAdminResult = HoloNETClientAdmin.Disconnect();

            //        if (!(holoNETClientAdminResult != null && !holoNETClientAdminResult.IsError && holoNETClientAdminResult.IsDisconnected))
            //            OASISErrorHandling.HandleError(ref result, $"Error Occured In HoloOASIS.DeActivateProvider calling HoloNETClientAdmin.Disconnect() method. Reason: {holoNETClientAdminResult.Message}");
            //    }

            //    if (HoloNETClientAppAgent != null && !HoloNETClientAppAgent.IsDisconnecting)
            //    {
            //        holoNETClientAppAgent = HoloNETClientAppAgent.Disconnect();

            //        if (!(holoNETClientAppAgent != null && !holoNETClientAppAgent.IsError && holoNETClientAppAgent.IsDisconnected))
            //            OASISErrorHandling.HandleError(ref result, $"Error Occured In HoloOASIS.DeActivateProvider calling HoloNETClientAdmin.Disconnect() method. Reason: {holoNETClientAdminResult.Message}");
            //    }

            //    if (HoloNETClientAdmin != null)
            //        HoloNETClientAdmin.OnError -= HoloNETClientAdmin_OnError;

            //    if (HoloNETClientAppAgent != null)
            //        HoloNETClientAppAgent.OnError -= HoloNETClientAppAgent_OnError;

            //    if (holoNETClientAdminResult.IsDisconnected && !holoNETClientAdminResult.IsError && holoNETClientAppAgent.IsDisconnected && !holoNETClientAppAgent.IsError)
            //    {
            //        result.Result = true;
            //        IsProviderActivated = false;
            //    }
            //}
            //catch (Exception e)
            //{
            //    OASISErrorHandling.HandleError(ref result, $"Error Occured In HoloOASIS Provider in DeActivateProvider method. Reason: {e}");
            //}

            //return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0) =>
            _avatars.LoadAsync(id, version);

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) =>
            Task.Run(() => _avatars.LoadAsync(id, version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0) =>
            _avatars.LoadByActionHashAsync(providerKey, version);

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) =>
            Task.Run(() => _avatars.LoadByActionHashAsync(providerKey, version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0) =>
            _avatars.LoadByEmailAsync(avatarEmail, version);

        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) =>
            Task.Run(() => _avatars.LoadByEmailAsync(avatarEmail, version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0) =>
            _avatars.LoadByUsernameAsync(avatarUsername, version);

        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0) =>
            Task.Run(() => _avatars.LoadByUsernameAsync(avatarUsername, version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0) =>
            _avatarDetails.LoadAsync(id, version);

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) =>
            Task.Run(() => _avatarDetails.LoadAsync(id, version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0) =>
            _avatarDetails.LoadByEmailAsync(avatarEmail, version);

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0) =>
            Task.Run(() => _avatarDetails.LoadByEmailAsync(avatarEmail, version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0) =>
            _avatarDetails.LoadByUsernameAsync(avatarUsername, version);

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0) =>
            Task.Run(() => _avatarDetails.LoadByUsernameAsync(avatarUsername, version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0) =>
            _avatars.LoadAllAsync(version);

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) =>
            Task.Run(() => _avatars.LoadAllAsync(version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0) =>
            _avatarDetails.LoadAllAsync(version);

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) =>
            Task.Run(() => _avatarDetails.LoadAllAsync(version)).GetAwaiter().GetResult();

        public override Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar) =>
            _avatars.SaveAsync(avatar);

        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) =>
            Task.Run(() => _avatars.SaveAsync(avatar)).GetAwaiter().GetResult();

        public override Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatarDetail) =>
            _avatarDetails.SaveAsync(avatarDetail);

        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail) =>
            Task.Run(() => _avatarDetails.SaveAsync(avatarDetail)).GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            try
            {
                OASISResult<IHolon> response = await _genericRepository.DeleteAsync(
                    HcObjectTypeEnum.Avatar, "id", id.ToString("D"), ZOME_DELETE_AVATAR_BY_ID_FUNCTION);

                if (response != null && !response.IsError && response.IsDeleted)
                {
                    result.Result = true;
                    result.IsDeleted = true;
                    result.DeletedCount = response.DeletedCount;
                    result.Message = "Avatar deleted successfully from Holochain";
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result, response?.Message ?? "Failed to delete avatar from Holochain");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error deleting avatar from Holochain: {ex.Message}", ex);
            }

            return result;
            
            //return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult(await DeleteAsync(HcObjectTypeEnum.Avatar, "id", id.ToString(), ZOME_DELETE_AVATAR_BY_ID_FUNCTION), new OASISResult<bool>());
        }

        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            try
            {
                OASISResult<IHolon> response = _genericRepository.Delete(HcObjectTypeEnum.Avatar, "id", id.ToString(), ZOME_DELETE_AVATAR_BY_ID_FUNCTION);

                if (response != null && !response.IsError && response.IsDeleted)
                {
                    result.Result = true;
                    result.IsDeleted = true;
                    result.DeletedCount = response.DeletedCount;
                    result.Message = "Avatar deleted successfully from Holochain";
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result, response?.Message ?? "Failed to delete avatar from Holochain");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error deleting avatar from Holochain: {ex.Message}", ex);
            }

            return result;

            //return Delete(HcObjectTypeEnum.Avatar, "id", id.ToString(), ZOME_DELETE_AVATAR_BY_ID_FUNCTION);
        }

        public override Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true) =>
            DeleteFoundAvatarAsync(_avatars.LoadByActionHashAsync(providerKey, 0), softDelete);

        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) =>
            Task.Run(() => DeleteFoundAvatarAsync(_avatars.LoadByActionHashAsync(providerKey, 0), softDelete)).GetAwaiter().GetResult();

        public override Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true) =>
            DeleteFoundAvatarAsync(_avatars.LoadByEmailAsync(avatarEmail, 0), softDelete);

        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true) =>
            Task.Run(() => DeleteFoundAvatarAsync(_avatars.LoadByEmailAsync(avatarEmail, 0), softDelete)).GetAwaiter().GetResult();

        public override Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true) =>
            DeleteFoundAvatarAsync(_avatars.LoadByUsernameAsync(avatarUsername, 0), softDelete);

        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true) =>
            Task.Run(() => DeleteFoundAvatarAsync(_avatars.LoadByUsernameAsync(avatarUsername, 0), softDelete)).GetAwaiter().GetResult();

        // Deleting by id removes every saved record of the account, so an earlier one cannot reappear.
        private async Task<OASISResult<bool>> DeleteFoundAvatarAsync(Task<OASISResult<IAvatar>> find, bool softDelete)
        {
            var found = await find.ConfigureAwait(false);
            return found.Result != null && !found.IsError
                ? await DeleteAvatarAsync(found.Result.Id, softDelete).ConfigureAwait(false)
                : new OASISResult<bool> { IsError = true, ErrorCode = found.ErrorCode, Message = found.Message, Exception = found.Exception };
        }

    }
}

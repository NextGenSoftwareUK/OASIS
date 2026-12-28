using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Context;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using System.Linq;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS
{
    public partial class SQLLiteDBOASIS : OASISStorageProviderBase, NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, IOASISStorageProvider, IOASISDBStorageProvider, IOASISLocalStorageProvider, IOASISNETProvider, IOASISSuperStar
    {
        public bool IsVersionControlEnabled { get; set; } = false;

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            OASISResult<bool> result = new OASISResult<bool>();

            try
            {
                var hasHistory = await HasMigrationHistoryAsync();
                using (var context = NewContext())
                {
                    if (hasHistory)
                        await context.Database.MigrateAsync();
                    else
                        await context.Database.EnsureCreatedAsync();
                }

                await EnsureRecordSchemaAsync().ConfigureAwait(false);

                result.Result = true;
                IsProviderActivated = true;
            }
            catch (Exception e)
            {
                IsProviderActivated = false;
                OASISErrorHandling.HandleError(ref result, $"Unknown Error Occured In SQLLiteDBOASIS Provider in ActivateProviderAsync. Reason: {e}", e);
            }

            return result;
        }

        public override OASISResult<bool> ActivateProvider()
        {
            OASISResult<bool> result = new OASISResult<bool>();

            try
            {
                var hasHistory = HasMigrationHistory();
                using (var context = NewContext())
                {
                    if (hasHistory)
                        context.Database.Migrate();
                    else
                        context.Database.EnsureCreated();
                }

                EnsureRecordSchemaAsync().GetAwaiter().GetResult();

                result.Result = true;
                IsProviderActivated = true;
            }
            catch (Exception e)
            {
                IsProviderActivated = false;
                OASISErrorHandling.HandleError(ref result, $"Unknown Error Occured In SQLLiteDBOASIS Provider in ActivateProvider. Reason: {e}", e);
            }

            return result;
        }

        private async Task<bool> HasMigrationHistoryAsync()
        {
            await using var context = NewContext();
            await context.Database.OpenConnectionAsync();
            try
            {
                await using var command = context.Database.GetDbConnection().CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='__EFMigrationsHistory'";
                return Convert.ToInt32(await command.ExecuteScalarAsync()) == 1;
            }
            finally { await context.Database.CloseConnectionAsync(); }
        }

        private bool HasMigrationHistory()
        {
            using var context = NewContext();
            context.Database.OpenConnection();
            try
            {
                using var command = context.Database.GetDbConnection().CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='__EFMigrationsHistory'";
                return Convert.ToInt32(command.ExecuteScalar()) == 1;
            }
            finally { context.Database.CloseConnection(); }
        }

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            IsProviderActivated = false;
            return new OASISResult<bool>(true);
        }

        public override OASISResult<bool> DeActivateProvider()
        {
            IsProviderActivated = false;
            return new OASISResult<bool>(true);
        }

        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true)
        {
            var result = _avatarRepository.DeleteAvatar(id, softDelete);
            return result;
        }

        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true)
        {
            var result = _avatarRepository.DeleteAvatar(providerKey, softDelete);
            return result;
        }

        public override Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        {
            var result = _avatarRepository.DeleteAvatarAsync(id, softDelete);
            return result;
        }

        public override Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true)
        {
            var result = _avatarRepository.DeleteAvatarAsync(providerKey, softDelete);
            return result;
        }

        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true)
        {
            var result = _avatarRepository.DeleteAvatarByEmail(avatarEmail, softDelete);
            return result;
        }

        public override Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true)
        {
            var result = _avatarRepository.DeleteAvatarByEmailAsync(avatarEmail, softDelete);
            return result;
        }

        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true)
        {
            var result = _avatarRepository.DeleteAvatarByUsername(avatarUsername, softDelete);
            return result;
        }

        public override Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true)
        {
            var result = _avatarRepository.DeleteAvatarByUsernameAsync(avatarUsername, softDelete);
            return result;
        }

        public override OASISResult<IHolon> DeleteHolon(Guid id)
        {
            var result = _holonRepository.DeleteHolon(id, softDelete: false);
            return result;
        }

        public override OASISResult<IHolon> DeleteHolon(string providerKey)
        {
            var result = _holonRepository.DeleteHolon(providerKey, softDelete: false);
            return result;
        }

        public override Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id)
        {
            var result = _holonRepository.DeleteHolonAsync(id, softDelete: false);
            return result;
        }

        public override Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey)
        {
            var result = _holonRepository.DeleteHolonAsync(providerKey, softDelete: false);
            return result;
        }

        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            try
            {
                var query = new NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.StoredRecordLocationQuery(geoLat, geoLong, radiusInMeters);
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProviderAsync().GetAwaiter().GetResult();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate SQLite provider: {activateResult.Message}", activateResult.Exception);
                        return result;
                    }
                }

                var avatarsResult = _avatarRepository.LoadAllAvatars();
                if (avatarsResult.IsError || avatarsResult.Result == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"Error loading avatars: {avatarsResult.Message}", avatarsResult.Exception);
                    return result;
                }

                var nearby = query.Select(avatarsResult.Result, avatar => avatar.IsActive && !avatar.IsDeleted);

                result = OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IEnumerable<IAvatar>, IEnumerable<IAvatar>>(avatarsResult);
                result.Result = nearby;
                result.IsError = false;
                result.Message = $"Found {nearby.Count} avatars within {radiusInMeters}m";
                result.IsLoaded = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting avatars near me from SQLite: {ex.Message}", ex);
            }
            return result;
        }

        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, HolonType Type)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var query = new NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.StoredRecordLocationQuery(geoLat, geoLong, radiusInMeters);
                if (!Enum.IsDefined(typeof(HolonType), Type)) throw new ArgumentOutOfRangeException(nameof(Type));
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProviderAsync().GetAwaiter().GetResult();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate SQLite provider: {activateResult.Message}", activateResult.Exception);
                        return result;
                    }
                }

                var holonsResult = _holonRepository.LoadAllHolons(HolonType.All, true, true, 0, 0, true, 0);
                if (holonsResult.IsError || holonsResult.Result == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"Error loading holons: {holonsResult.Message}", holonsResult.Exception);
                    return result;
                }

                var nearby = query.Select(holonsResult.Result, holon => holon.IsActive && !holon.IsDeleted && (Type == HolonType.All || holon.HolonType == Type));

                result = OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IEnumerable<IHolon>, IEnumerable<IHolon>>(holonsResult);
                result.Result = nearby;
                result.IsError = false;
                result.Message = $"Found {nearby.Count} holons within {radiusInMeters}m";
                result.IsLoaded = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting holons near me from SQLite: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0)
        {
            var result = _avatarDetailRepository.LoadAllAvatarDetails(version);
            return result;
        }

        public override Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        {
            var result = _avatarDetailRepository.LoadAllAvatarDetailsAsync(version);
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0)
        {
            var result = _avatarRepository.LoadAllAvatars(version);
            return result;
        }

        public override Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        {
            var result = _avatarRepository.LoadAllAvatarsAsync(version);
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = _holonRepository.LoadAllHolons(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, version);
            return result;
        }

        public override Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = _holonRepository.LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, version);
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatar(Guid Id, int version = 0)
        {
            var result = _avatarRepository.LoadAvatar(Id, version);
            return result;
        }

        //public override OASISResult<IAvatar> LoadAvatar(string username, int version = 0)
        //{
        //    var result = _avatarRepository.LoadAvatar(username, version);
        //    return result;
        //}

        public OASISResult<IAvatar> LoadAvatar(string username, string password, int version = 0)
        {
            return LoadAvatarAsync(username, password, version).Result;
        }

        public async Task<OASISResult<IAvatar>> LoadAvatarAsync(string username, string password, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = await ActivateProviderAsync();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate SQLite provider: {activateResult.Message}");
                        return result;
                    }
                }

                // Load avatar by username and verify password
                var avatarResult = await _avatarRepository.LoadAvatarAsync(username, version);
                if (avatarResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Error loading avatar: {avatarResult.Message}");
                    return result;
                }

                if (avatarResult.Result != null)
                {
                    // Verify password (in a real implementation, this would hash and compare)
                    if (avatarResult.Result.Password == password)
                    {
                        result.Result = avatarResult.Result;
                        result.IsError = false;
                        result.Message = "Avatar loaded successfully from SQLite";
                    }
                    else
                    {
                        OASISErrorHandling.HandleError(ref result, "Invalid password");
                    }
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result, "Avatar not found");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error loading avatar from SQLite: {ex.Message}", ex);
            }
            return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid Id, int version = 0)
        {
            var result = _avatarRepository.LoadAvatarAsync(Id, version);
            return result;
        }

        //public override Task<OASISResult<IAvatar>> LoadAvatarAsync(string username, int version = 0)
        //{
        //    var result = _avatarRepository.LoadAvatarAsync(username, version);
        //    return result;
        //}

        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0)
        {
            var result = _avatarRepository.LoadAvatarByEmail(avatarEmail, version);
            return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = _avatarRepository.LoadAvatarByEmailAsync(avatarEmail, version);
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0)
        {
            var result = _avatarRepository.LoadAvatarByUsername(avatarUsername, version);
            return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0)
        {
            var result = _avatarRepository.LoadAvatarByUsernameAsync(avatarUsername, version);
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0)
        {
            var result = _avatarDetailRepository.LoadAvatarDetail(id, version);
            return result;
        }

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        {
            var result = _avatarDetailRepository.LoadAvatarDetailAsync(id, version);
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0)
        {
            var result = _avatarDetailRepository.LoadAvatarDetailByEmail(avatarEmail, version);
            return result;
        }

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = _avatarDetailRepository.LoadAvatarDetailByEmailAsync(avatarEmail, version);
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0)
        {
            var result = _avatarDetailRepository.LoadAvatarDetailByUsername(avatarUsername, version);
            return result;
        }

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0)
        {
            var result = _avatarDetailRepository.LoadAvatarDetailByUsernameAsync(avatarUsername, version);
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0)
        {
            var result = _avatarRepository.LoadAvatarByProviderKey(providerKey, version);
            return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
        {
            var result = _avatarRepository.LoadAvatarByProviderKeyAsync(providerKey, version);
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByVerificationToken(string verificationToken, int version = 0)
            => _avatarRepository.LoadAvatarByVerificationToken(verificationToken, version);

        public override Task<OASISResult<IAvatar>> LoadAvatarByVerificationTokenAsync(string verificationToken, int version = 0)
            => _avatarRepository.LoadAvatarByVerificationTokenAsync(verificationToken, version);

        public override OASISResult<IAvatar> LoadAvatarByResetToken(string resetToken, int version = 0)
            => _avatarRepository.LoadAvatarByResetToken(resetToken, version);

        public override Task<OASISResult<IAvatar>> LoadAvatarByResetTokenAsync(string resetToken, int version = 0)
            => _avatarRepository.LoadAvatarByResetTokenAsync(resetToken, version);

        public override OASISResult<IAvatar> LoadAvatarByRefreshToken(string refreshToken, int version = 0)
            => _avatarRepository.LoadAvatarByRefreshToken(refreshToken, version);

        public override Task<OASISResult<IAvatar>> LoadAvatarByRefreshTokenAsync(string refreshToken, int version = 0)
            => _avatarRepository.LoadAvatarByRefreshTokenAsync(refreshToken, version);

        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = _holonRepository.LoadHolon(id, loadChildren, recursive, maxChildDepth, continueOnError, version);
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = _holonRepository.LoadHolon(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, version);
            return result;
        }

    }
}

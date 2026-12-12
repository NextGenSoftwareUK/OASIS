using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS
{
    /// <summary>Decentraland knows users by Ethereum address, so an avatar id is resolved to its linked address first.</summary>
    public partial class DecentralandOASIS
    {
        internal Func<Guid, OASISResult<string>> AddressForAvatar { get; set; } =
            id => KeyManager.Instance.GetProviderUniqueStorageKeyForAvatarById(id, Core.Enums.ProviderType.DecentralandOASIS);

        private async Task<OASISResult<T>> ForAvatarAsync<T>(Guid avatarId, Func<string, Task<OASISResult<T>>> byAddress)
        {
            var address = AddressForAvatar(avatarId);
            if (!address.IsError && !string.IsNullOrEmpty(address.Result)) return await byAddress(address.Result);
            var result = new OASISResult<T>();
            OASISErrorHandling.HandleError(ref result, $"DecentralandOASIS: avatar {avatarId} has no linked Ethereum address. {address.Message}");
            return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int v = 0)
            => ForAvatarAsync(id, address => LoadAvatarByProviderKeyAsync(address, v));

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int v = 0)
            => ForAvatarAsync(id, address => LoadAvatarDetailByUsernameAsync(address, v));

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid id, int v = 0)
            => ForAvatarAsync(id, address => ExportAllDataForAvatarByUsernameAsync(address, v));
    }
}

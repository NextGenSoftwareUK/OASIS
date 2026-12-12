using System;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PushProtocolOASIS
{
    /// <summary>Avatar details are the Push user profile of a wallet address.</summary>
    public partial class PushProtocolOASIS
    {
        internal Func<Guid, OASISResult<string>> AddressForAvatar { get; set; } =
            id => KeyManager.Instance.GetProviderUniqueStorageKeyForAvatarById(id, Core.Enums.ProviderType.PushProtocolOASIS);

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var address = avatarUsername.Substring(avatarUsername.LastIndexOf(':') + 1);
                using var response = await _httpClient.GetAsync($"apis/v2/users/?caip10=eip155:{Uri.EscapeDataString(address)}");
                response.EnsureSuccessStatusCode();
                var user = await response.Content.ReadFromJsonAsync<JsonElement>();
                if (user.ValueKind != JsonValueKind.Object || !user.TryGetProperty("did", out var did))
                    throw new InvalidOperationException($"no Push user for '{avatarUsername}'.");

                var detail = new AvatarDetail { Username = avatarUsername };
                detail.ProviderUniqueStorageKey[Core.Enums.ProviderType.PushProtocolOASIS] = avatarUsername;
                detail.MetaData["push_did"] = did.GetString();
                if (user.TryGetProperty("profile", out var profile) && profile.ValueKind == JsonValueKind.Object)
                {
                    if (profile.TryGetProperty("desc", out var desc) && desc.ValueKind == JsonValueKind.String) detail.Description = desc.GetString();
                    if (profile.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String) detail.MetaData["push_name"] = name.GetString();
                    if (profile.TryGetProperty("picture", out var picture) && picture.ValueKind == JsonValueKind.String) detail.Portrait = picture.GetString();
                }
                result.Result = detail;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, "PushProtocolOASIS: " + ex.Message, ex); }
            return result;
        }

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        {
            var address = AddressForAvatar(id);
            if (!address.IsError && !string.IsNullOrEmpty(address.Result)) return await LoadAvatarDetailByUsernameAsync(address.Result, version);
            var result = new OASISResult<IAvatarDetail>();
            OASISErrorHandling.HandleError(ref result, $"PushProtocolOASIS: avatar {id} has no linked wallet address. {address.Message}");
            return result;
        }
    }
}

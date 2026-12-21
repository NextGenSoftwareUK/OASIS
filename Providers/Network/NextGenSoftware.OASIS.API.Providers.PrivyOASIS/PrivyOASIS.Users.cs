using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PrivyOASIS
{
    /// <summary>
    /// Avatars are the app's Privy users (https://docs.privy.io/api-reference/users/get-all). The provider key is the
    /// Privy DID and the avatar id is derived from it. The username is the first username on a linked social account.
    /// Privy has no soft delete, so deletes require softDelete: false.
    /// </summary>
    public partial class PrivyOASIS
    {
        private const string UsersUrl = "https://api.privy.io/v1/users";

        private sealed record PrivyUser(string Did, string Email, IReadOnlyList<string> Usernames, DateTime Created)
        {
            public Guid Id => new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(Did)).AsSpan(0, 16));
        }

        private static PrivyUser ReadUser(JsonElement user)
        {
            string email = null;
            var usernames = new List<string>();
            foreach (var account in user.GetProperty("linked_accounts").EnumerateArray())
            {
                if (account.GetProperty("type").GetString() == "email")
                    email ??= account.GetProperty("address").GetString();
                else if (account.TryGetProperty("username", out var name) && name.ValueKind == JsonValueKind.String)
                    usernames.Add(name.GetString());
            }
            return new PrivyUser(user.GetProperty("id").GetString(), email, usernames,
                DateTimeOffset.FromUnixTimeSeconds((long)user.GetProperty("created_at").GetDouble()).UtcDateTime);
        }

        /// <summary>Returns null when Privy answers 404.</summary>
        private async Task<PrivyUser> FetchUserAsync(HttpMethod method, string url, object body = null)
        {
            using var request = new HttpRequestMessage(method, url);
            if (body != null) request.Content = JsonContent.Create(body);
            using var response = await _http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return ReadUser(json.RootElement);
        }

        private async Task<List<PrivyUser>> FetchAllUsersAsync()
        {
            var users = new List<PrivyUser>();
            string cursor = null;
            do
            {
                var url = UsersUrl + "?limit=100" + (cursor == null ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
                using var response = await _http.GetAsync(url);
                response.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                users.AddRange(json.RootElement.GetProperty("data").EnumerateArray().Select(ReadUser));
                cursor = json.RootElement.TryGetProperty("next_cursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
            } while (!string.IsNullOrEmpty(cursor));
            return users;
        }

        private Task<PrivyUser> ByDidAsync(string did) => FetchUserAsync(HttpMethod.Get, UsersUrl + "/" + Uri.EscapeDataString(did));
        private Task<PrivyUser> ByEmailAsync(string email) => FetchUserAsync(HttpMethod.Post, UsersUrl + "/email/address", new { address = email });
        private async Task<PrivyUser> ByIdAsync(Guid id) => (await FetchAllUsersAsync()).FirstOrDefault(u => u.Id == id);
        private async Task<PrivyUser> ByUsernameAsync(string username)
            => (await FetchAllUsersAsync()).FirstOrDefault(u => u.Usernames.Contains(username, StringComparer.OrdinalIgnoreCase));

        private IAvatar ToAvatar(PrivyUser user)
        {
            var avatar = new Avatar { Id = user.Id, Email = user.Email, Username = user.Usernames.FirstOrDefault() ?? user.Email, CreatedDate = user.Created };
            avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.PrivyOASIS] = user.Did;
            return avatar;
        }

        private IAvatarDetail ToDetail(PrivyUser user)
        {
            var detail = new AvatarDetail { Id = user.Id, Email = user.Email, Username = user.Usernames.FirstOrDefault() ?? user.Email, CreatedDate = user.Created };
            detail.ProviderUniqueStorageKey[Core.Enums.ProviderType.PrivyOASIS] = user.Did;
            return detail;
        }

        private static async Task<OASISResult<T>> RunAsync<T>(string operation, Func<Task<T>> body)
        {
            var result = new OASISResult<T>();
            try
            {
                result.Result = await body();
                if (result.Result == null) OASISErrorHandling.HandleError(ref result, $"PrivyOASIS {operation}: no matching Privy user.");
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"PrivyOASIS {operation} failed: {ex.Message}", ex); }
            return result;
        }

        private async Task<OASISResult<bool>> DeleteUserAsync(Func<Task<PrivyUser>> find, bool softDelete)
        {
            var result = new OASISResult<bool>();
            if (softDelete)
            {
                OASISErrorHandling.HandleError(ref result, "PrivyOASIS cannot soft delete: Privy only deletes users permanently. Pass softDelete: false.");
                return result;
            }
            try
            {
                var user = await find();
                if (user == null) { OASISErrorHandling.HandleError(ref result, "PrivyOASIS: no matching Privy user."); return result; }
                using var response = await _http.DeleteAsync(UsersUrl + "/" + Uri.EscapeDataString(user.Did));
                response.EnsureSuccessStatusCode();
                result.Result = true;
                result.DeletedCount = 1;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"PrivyOASIS delete failed: {ex.Message}", ex); }
            return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
            => RunAsync(nameof(LoadAvatarByProviderKeyAsync), async () => await ByDidAsync(providerKey) is { } u ? ToAvatar(u) : null);
        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => LoadAvatarByProviderKeyAsync(providerKey, version).Result;

        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
            => RunAsync(nameof(LoadAvatarAsync), async () => await ByIdAsync(id) is { } u ? ToAvatar(u) : null);
        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;

        public override Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
            => RunAsync(nameof(LoadAvatarByEmailAsync), async () => await ByEmailAsync(avatarEmail) is { } u ? ToAvatar(u) : null);
        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;

        public override Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0)
            => RunAsync(nameof(LoadAvatarByUsernameAsync), async () => await ByUsernameAsync(avatarUsername) is { } u ? ToAvatar(u) : null);
        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0) => LoadAvatarByUsernameAsync(avatarUsername, version).Result;

        public override Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
            => RunAsync<IEnumerable<IAvatar>>(nameof(LoadAllAvatarsAsync), async () => (await FetchAllUsersAsync()).Select(ToAvatar).ToList());
        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
            => RunAsync(nameof(LoadAvatarDetailAsync), async () => await ByIdAsync(id) is { } u ? ToDetail(u) : null);
        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0)
            => RunAsync(nameof(LoadAvatarDetailByEmailAsync), async () => await ByEmailAsync(avatarEmail) is { } u ? ToDetail(u) : null);
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0) => LoadAvatarDetailByEmailAsync(avatarEmail, version).Result;

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0)
            => RunAsync(nameof(LoadAvatarDetailByUsernameAsync), async () => await ByUsernameAsync(avatarUsername) is { } u ? ToDetail(u) : null);
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0) => LoadAvatarDetailByUsernameAsync(avatarUsername, version).Result;

        public override Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
            => RunAsync<IEnumerable<IAvatarDetail>>(nameof(LoadAllAvatarDetailsAsync), async () => (await FetchAllUsersAsync()).Select(ToDetail).ToList());
        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;

        public override Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true) => DeleteUserAsync(() => ByIdAsync(id), softDelete);
        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;
        public override Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true) => DeleteUserAsync(() => ByDidAsync(providerKey), softDelete);
        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) => DeleteAvatarAsync(providerKey, softDelete).Result;
        public override Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true) => DeleteUserAsync(() => ByEmailAsync(avatarEmail), softDelete);
        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true) => DeleteAvatarByEmailAsync(avatarEmail, softDelete).Result;
        public override Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true) => DeleteUserAsync(() => ByUsernameAsync(avatarUsername), softDelete);
        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true) => DeleteAvatarByUsernameAsync(avatarUsername, softDelete).Result;
    }
}

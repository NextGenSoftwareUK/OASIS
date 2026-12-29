using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.FarcasterOASIS
{
    /// <summary>
    /// Reads served by a Snapchain node (https://snapchain.farcaster.xyz/reference/httpapi/casts), set with the
    /// snapchainEndpoint constructor argument or SNAPCHAIN_ENDPOINT. A cast's provider key is "fid:0xhash".
    /// </summary>
    public partial class FarcasterOASIS
    {
        private readonly HttpClient _snapchain;

        private static HttpClient CreateSnapchainClient(string endpoint) => string.IsNullOrWhiteSpace(endpoint)
            ? null
            : new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient { BaseAddress = new Uri(endpoint.TrimEnd('/') + "/") };

        private async Task<OASISResult<IEnumerable<IHolon>>> LoadCastRepliesAsync(string providerKey, HolonType type)
        {
            var parts = providerKey?.Split(':') ?? Array.Empty<string>();
            if (parts.Length != 2 || !ulong.TryParse(parts[0], out var fid) || !parts[1].StartsWith("0x", StringComparison.Ordinal))
                return SnapchainError("A parent cast's provider key is \"fid:0xhash\".");
            if (type != HolonType.All && type != HolonType.Holon)
                return new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()) { IsLoaded = true };
            return await ReadCastsAsync($"v1/castsByParent?fid={fid}&hash={Uri.EscapeDataString(parts[1])}");
        }

        private async Task<OASISResult<IEnumerable<IHolon>>> ExportCastsByAvatarIdAsync(Guid avatarId)
        {
            var keys = KeyManager.Instance.GetProviderPublicKeysForAvatarById(avatarId, Core.Enums.ProviderType.FarcasterOASIS);
            var fid = keys.IsError ? null : keys.Result?.FirstOrDefault();
            return ulong.TryParse(fid, out var number)
                ? await ReadCastsAsync($"v1/castsByFid?fid={number}")
                : SnapchainError("No Farcaster FID is linked to this avatar.");
        }

        private async Task<OASISResult<IEnumerable<IHolon>>> ExportCastsByUsernameAsync(string username)
        {
            if (_snapchain == null) return SnapchainError(SnapchainRequired);
            if (string.IsNullOrWhiteSpace(username)) return SnapchainError("A username is required.");
            try
            {
                using var response = await _snapchain.GetAsync("v1/userNameProofByName?name=" + Uri.EscapeDataString(username));
                if (!response.IsSuccessStatusCode)
                    return SnapchainError($"Snapchain has no name proof for '{username}' ({(int)response.StatusCode}).");
                using var proof = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return await ReadCastsAsync($"v1/castsByFid?fid={proof.RootElement.GetProperty("fid").GetUInt64()}");
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or TaskCanceledException)
            {
                return SnapchainError($"Error resolving '{username}': {ex.Message}", ex);
            }
        }

        /// <summary>Follows every page; a failed page fails the whole read rather than returning part of the casts.</summary>
        private async Task<OASISResult<IEnumerable<IHolon>>> ReadCastsAsync(string query)
        {
            if (_snapchain == null) return SnapchainError(SnapchainRequired);
            try
            {
                var casts = new List<IHolon>();
                var pageToken = string.Empty;
                do
                {
                    var url = query + "&pageSize=1000" + (pageToken.Length == 0 ? "" : "&pageToken=" + Uri.EscapeDataString(pageToken));
                    using var response = await _snapchain.GetAsync(url);
                    if (!response.IsSuccessStatusCode)
                        return SnapchainError($"Snapchain refused the cast read ({(int)response.StatusCode}).");
                    using var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    foreach (var message in page.RootElement.GetProperty("messages").EnumerateArray())
                    {
                        var data = message.GetProperty("data");
                        if (data.GetProperty("type").GetString() != "MESSAGE_TYPE_CAST_ADD") continue;
                        casts.Add(MapSnapchainCast(data, message.GetProperty("hash").GetString()));
                    }
                    pageToken = page.RootElement.TryGetProperty("nextPageToken", out var next) ? next.GetString() ?? "" : "";
                } while (pageToken.Length > 0);
                return new OASISResult<IEnumerable<IHolon>>(casts) { IsLoaded = true, LoadedCount = casts.Count };
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException)
            {
                return SnapchainError($"Error reading casts: {ex.Message}", ex);
            }
        }

        private static IHolon MapSnapchainCast(JsonElement data, string hash)
        {
            var text = data.GetProperty("castAddBody").GetProperty("text").GetString() ?? string.Empty;
            var fid = data.GetProperty("fid").GetUInt64();
            var holon = new Holon { Name = text.Length > 80 ? text[..80] : text, Description = text };
            holon.MetaData["CastHash"] = hash;
            holon.MetaData["AuthorFid"] = fid.ToString();
            holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.FarcasterOASIS] = $"{fid}:{hash}";
            return holon;
        }

        private const string SnapchainRequired = "This read needs a Snapchain node: pass snapchainEndpoint or set SNAPCHAIN_ENDPOINT.";

        private static OASISResult<IEnumerable<IHolon>> SnapchainError(string message, Exception ex = null)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            OASISErrorHandling.HandleError(ref result, "FarcasterOASIS: " + message, ex);
            return result;
        }
    }
}

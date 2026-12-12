using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DiscordOASIS
{
    /// <summary>
    /// Guild-wide message reads: every text and announcement channel, and Discord's guild message search
    /// (https://docs.discord.com/developers/resources/message). Requires DISCORD_GUILD_ID.
    /// </summary>
    public partial class DiscordOASIS
    {
        private string GuildId => !string.IsNullOrEmpty(_guildId) ? _guildId
            : throw new InvalidOperationException("DISCORD_GUILD_ID must be set.");

        private async Task<JsonDocument> GetJsonAsync(string url)
        {
            using var response = await _http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            // 202 means Discord has not finished indexing the guild, so there are no results yet.
            if (response.StatusCode == HttpStatusCode.Accepted)
                throw new InvalidOperationException("Discord is still indexing this guild; try the search again later.");
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        }

        private async Task<List<IHolon>> SearchGuildMessagesAsync(string filter)
        {
            var holons = new List<IHolon>();
            var offset = 0;
            while (true)
            {
                using var json = await GetJsonAsync($"{ApiBase}/guilds/{GuildId}/messages/search?{filter}&limit=25&offset={offset}");
                var groups = json.RootElement.GetProperty("messages");
                foreach (var group in groups.EnumerateArray())
                    foreach (var message in group.EnumerateArray())
                        holons.Add(MapMessageToHolon(message, message.GetProperty("channel_id").GetString()));
                offset += 25;
                if (groups.GetArrayLength() == 0 || offset >= json.RootElement.GetProperty("total_results").GetInt32()) return holons;
                if (offset > 9975) throw new InvalidOperationException("Discord search cannot page past 10000 results; narrow the query.");
            }
        }

        private static async Task<OASISResult<T>> RunAsync<T>(string operation, Func<Task<T>> body)
        {
            var result = new OASISResult<T>();
            try { result.Result = await body(); }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"DiscordOASIS {operation} failed: {ex.Message}", ex); }
            return result;
        }

        private async Task<List<IHolon>> LoadGuildMessagesAsync()
        {
            using var channels = await GetJsonAsync($"{ApiBase}/guilds/{GuildId}/channels");
            var holons = new List<IHolon>();
            // 0 = text channel, 5 = announcement channel
            foreach (var channel in channels.RootElement.EnumerateArray().Where(c => c.GetProperty("type").GetInt32() is 0 or 5))
            {
                var messages = await LoadHolonsForParentAsync(channel.GetProperty("id").GetString());
                if (messages.IsError) throw new InvalidOperationException(messages.Message);
                holons.AddRange(messages.Result);
            }
            return holons;
        }

        public override Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType type = HolonType.All,
            bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0,
            bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => RunAsync<IEnumerable<IHolon>>(nameof(LoadAllHolonsAsync), async () =>
                (await LoadGuildMessagesAsync()).Where(h => type == HolonType.All || h.HolonType == type).ToList());

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0)
            => RunAsync<IEnumerable<IHolon>>(nameof(ExportAllAsync), async () => await LoadGuildMessagesAsync());

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
            => RunAsync<IEnumerable<IHolon>>(nameof(ExportAllDataForAvatarByUsernameAsync), async () =>
            {
                var avatar = await LoadAvatarByUsernameAsync(avatarUsername);
                if (avatar.IsError || avatar.Result == null) throw new InvalidOperationException(avatar.Message);
                return await SearchGuildMessagesAsync("author_id=" + Uri.EscapeDataString(avatar.Result.MetaData["discord_id"].ToString()));
            });

        public override Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true,
            bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
            => RunAsync<ISearchResults>(nameof(SearchAsync), async () =>
            {
                var queries = searchParams?.SearchGroups?.OfType<ISearchTextGroup>().Select(g => g.SearchQuery)
                    .Where(q => !string.IsNullOrWhiteSpace(q)).ToList();
                if (queries == null || queries.Count == 0) throw new ArgumentException("A text search group is required.");
                var holons = new List<IHolon>();
                foreach (var query in queries)
                    holons.AddRange(await SearchGuildMessagesAsync("content=" + Uri.EscapeDataString(query)));
                var found = holons.GroupBy(h => h.MetaData["discord_provider_key"]).Select(g => g.First()).ToList();
                return new SearchResults { SearchResultHolons = found, NumberOfResults = found.Count };
            });

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        {
            var result = new OASISResult<bool>();
            foreach (var holon in holons)
            {
                var saved = await SaveHolonAsync(holon);
                if (saved.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"DiscordOASIS import stopped at holon {holon.Id}: {saved.Message}", saved.Exception);
                    return result;
                }
                result.SavedCount++;
            }
            result.Result = true;
            return result;
        }
    }
}

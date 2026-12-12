using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS.UnitTests")]

namespace NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS
{
    /// <summary>
    /// Reads go through Sui's GraphQL RPC: JSON-RPC was switched off on the public full nodes
    /// (https://docs.sui.io/develop/accessing-data/json-rpc-migration).
    /// </summary>
    public partial class SuiZkLoginOASIS
    {
        private const int PageSize = 50;
        private const int MaximumPages = 200;

        /// <summary>Finds the Sui address linked to an OASIS avatar.</summary>
        internal Func<Guid, OASISResult<string>> AddressForAvatar { get; set; } =
            id => KeyManager.Instance.GetProviderUniqueStorageKeyForAvatarById(id, Core.Enums.ProviderType.SuiZkLoginOASIS);

        private async Task<JsonElement> QueryAsync(string query, object variables = null)
        {
            // A buffered body sends Content-Length; the public endpoint rejects the chunked body PostAsJsonAsync produces.
            using var content = new System.Net.Http.StringContent(JsonSerializer.Serialize(new { query, variables }), System.Text.Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(_rpcUrl, content);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (body.TryGetProperty("errors", out var errors)) throw new InvalidOperationException(errors.GetRawText());
            return body.GetProperty("data");
        }

        private static async Task<OASISResult<T>> RunAsync<T>(Func<Task<T>> operation)
        {
            var result = new OASISResult<T>();
            try { result.Result = await operation(); }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, "SuiZkLoginOASIS: " + ex.Message, ex); }
            return result;
        }

        private static IHolon ToHolon(string address, JsonElement contents)
        {
            var holon = new Holon { Name = address };
            holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.SuiZkLoginOASIS] = address;
            if (contents.ValueKind != JsonValueKind.Object) return holon;
            holon.MetaData["sui_type"] = contents.GetProperty("type").GetProperty("repr").GetString();
            if (contents.TryGetProperty("display", out var display) && display.ValueKind == JsonValueKind.Object
                && display.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Object
                && output.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                holon.Name = name.GetString();
            return holon;
        }

        /// <summary>Every object the address owns, following the cursor to the last page.</summary>
        private async Task<IEnumerable<IHolon>> OwnedObjectsAsync(string address)
        {
            var holons = new List<IHolon>();
            string cursor = null;
            for (var page = 0; page < MaximumPages; page++)
            {
                var data = await QueryAsync("query($a: SuiAddress!, $c: String, $n: Int) { address(address: $a) { objects(first: $n, after: $c) { pageInfo { hasNextPage endCursor } nodes { address contents { type { repr } display { output } } } } } }",
                    new { a = address, c = cursor, n = PageSize });
                var owner = data.GetProperty("address");
                if (owner.ValueKind == JsonValueKind.Null) return holons;
                var objects = owner.GetProperty("objects");
                foreach (var node in objects.GetProperty("nodes").EnumerateArray())
                    holons.Add(ToHolon(node.GetProperty("address").GetString(), node.GetProperty("contents")));
                var info = objects.GetProperty("pageInfo");
                if (!info.GetProperty("hasNextPage").GetBoolean()) return holons;
                cursor = info.GetProperty("endCursor").GetString();
            }
            throw new InvalidOperationException($"{address} owns more than {PageSize * MaximumPages} objects; the list would be incomplete.");
        }

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            var result = await RunAsync(async () => !string.IsNullOrEmpty((await QueryAsync("{ chainIdentifier }")).GetProperty("chainIdentifier").GetString()));
            if (!result.IsError) { _isActivated = true; result.Message = "SuiZkLoginOASIS activated."; }
            return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
            => RunAsync<IAvatar>(async () =>
            {
                var objects = await OwnedObjectsAsync(providerKey);
                var avatar = new Avatar { Username = providerKey };
                avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.SuiZkLoginOASIS] = providerKey;
                avatar.MetaData["sui_address"] = providerKey;
                avatar.MetaData["sui_owned_object_count"] = System.Linq.Enumerable.Count(objects).ToString();
                return avatar;
            });

        public override Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0)
            => LoadAvatarByProviderKeyAsync(avatarUsername, version);

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0)
            => RunAsync<IAvatarDetail>(async () =>
            {
                var objects = await OwnedObjectsAsync(avatarUsername);
                var detail = new AvatarDetail { Username = avatarUsername };
                detail.ProviderUniqueStorageKey[Core.Enums.ProviderType.SuiZkLoginOASIS] = avatarUsername;
                detail.MetaData["sui_address"] = avatarUsername;
                detail.MetaData["sui_owned_object_count"] = System.Linq.Enumerable.Count(objects).ToString();
                return detail;
            });

        private async Task<OASISResult<T>> ForAvatarAsync<T>(Guid avatarId, Func<string, Task<OASISResult<T>>> byAddress)
        {
            var address = AddressForAvatar(avatarId);
            if (!address.IsError && !string.IsNullOrEmpty(address.Result)) return await byAddress(address.Result);
            var result = new OASISResult<T>();
            OASISErrorHandling.HandleError(ref result, $"SuiZkLoginOASIS: avatar {avatarId} has no linked Sui address. {address.Message}");
            return result;
        }

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
            => ForAvatarAsync(id, address => LoadAvatarDetailByUsernameAsync(address, version));

        public override Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => RunAsync(async () =>
            {
                var data = await QueryAsync("query($a: SuiAddress!) { object(address: $a) { address asMoveObject { contents { type { repr } display { output } } } } }", new { a = providerKey });
                var obj = data.GetProperty("object");
                if (obj.ValueKind == JsonValueKind.Null) throw new InvalidOperationException($"object {providerKey} was not found.");
                var move = obj.GetProperty("asMoveObject");
                return ToHolon(obj.GetProperty("address").GetString(), move.ValueKind == JsonValueKind.Object ? move.GetProperty("contents") : default);
            });

        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => RunAsync(() => OwnedObjectsAsync(providerKey));

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
            => RunAsync(() => OwnedObjectsAsync(avatarUsername));

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
            => ForAvatarAsync(avatarId, address => ExportAllDataForAvatarByUsernameAsync(address, version));

        /// <summary>The search text is a Move struct type. Returns the first page of matching objects and says when there are more.</summary>
        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        {
            var type = searchParams?.SearchGroups?.OfType<SearchTextGroup>().FirstOrDefault()?.SearchQuery;
            var more = false;
            var result = await RunAsync<ISearchResults>(async () =>
            {
                if (string.IsNullOrWhiteSpace(type)) throw new ArgumentException("search needs a Move struct type as its text.");
                var data = await QueryAsync("query($t: String!, $n: Int) { objects(filter: { type: $t }, first: $n) { pageInfo { hasNextPage } nodes { address asMoveObject { contents { type { repr } display { output } } } } } }", new { t = type, n = PageSize });
                var objects = data.GetProperty("objects");
                more = objects.GetProperty("pageInfo").GetProperty("hasNextPage").GetBoolean();
                var found = new SearchResults();
                foreach (var node in objects.GetProperty("nodes").EnumerateArray())
                {
                    var move = node.GetProperty("asMoveObject");
                    found.SearchResultHolons.Add(ToHolon(node.GetProperty("address").GetString(), move.ValueKind == JsonValueKind.Object ? move.GetProperty("contents") : default));
                }
                return found;
            });
            if (more) result.Message = $"First {PageSize} objects of {type}; more exist.";
            return result;
        }
    }
}

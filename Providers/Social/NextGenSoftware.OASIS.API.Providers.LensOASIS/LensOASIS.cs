using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.LensOASIS
{
    /// <summary>
    /// OASIS provider for the Lens Protocol decentralised social graph (https://lens.xyz).
    /// Lens is an EVM-based social graph on Polygon (and Lens Network L2 from v2 onwards).
    ///
    /// OASIS mapping:
    ///   Lens Profile  → OASIS Avatar  (provider key = profile address or handle, e.g. "lens/stani")
    ///   Post (kind=1) → OASIS Holon
    ///
    /// Reading is fully public via the Lens v2 GraphQL API (no authentication required).
    /// Writing (creating posts/profiles) requires an EVM wallet signature and is exposed via
    /// CreatePostAsync (returns the typed-data hash for the caller to sign and broadcast).
    ///
    /// API endpoint: https://api.lens.xyz/graphql (Lens Protocol v3 mainnet)
    /// Docs: https://docs.lens.xyz/docs/sdk-overview
    /// </summary>
    public class LensOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISNETProvider
    {
        /// <summary>
        /// When true this provider stores a new record per save and links to the previous
        /// version (blockchain-style) instead of updating in place.
        /// </summary>
        public bool IsVersionControlEnabled { get; set; }

        private readonly HttpClient _httpClient;
        private readonly bool _hasAccessToken;
        // Grove immutable upload for Lens mainnet (https://lens.xyz/docs/storage/usage/upload).
        private const string GroveUploadEndpoint = "https://api.grove.storage/?chain_id=232";
        private const string GraphQlEndpoint = "https://api.lens.xyz/graphql";
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }

        /// <param name="accessToken">
        /// Optional Lens Protocol JWT access token for write operations.
        /// Obtain via Challenge + Authenticate mutation flow with an EVM wallet.
        /// If null, only read operations work.
        /// </param>
        public LensOASIS(string accessToken = null) : this(accessToken, new HttpClientHandler()) { }

        public LensOASIS(string accessToken, HttpMessageHandler handler)
        {
            _hasAccessToken = !string.IsNullOrEmpty(accessToken);
            _httpClient = new HttpClient(handler);
            _httpClient.DefaultRequestHeaders.Add("Accept", "application/json");
            if (!string.IsNullOrEmpty(accessToken))
                _httpClient.DefaultRequestHeaders.Add("x-access-token", accessToken);

            ProviderName = "LensOASIS";
            ProviderDescription = "Lens Protocol decentralised social graph provider (GraphQL v2)";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.LensOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network));
        }

        // ─── Activation ──────────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            var result = new OASISResult<bool>();
            try
            {
                // Ping the GraphQL API with the stats query — no auth required
                const string query = @"{ ""query"": ""{ globalProtocolStats { totalProfiles } }"" }";
                var response = await PostGraphQlAsync(query);

                if (response.RootElement.TryGetProperty("data", out var data)
                    && data.TryGetProperty("globalProtocolStats", out _))
                {
                    _isActivated = true;
                    result.Result = true;
                    result.Message = "LensOASIS provider activated — Lens Protocol v2 API reachable.";
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result,
                        "LensOASIS: Unexpected response from Lens GraphQL health check.");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result,
                    $"LensOASIS: Error activating provider: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().Result;

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            _isActivated = false;
            return await Task.FromResult(new OASISResult<bool>
            {
                Result = true,
                Message = "LensOASIS provider deactivated."
            });
        }

        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().Result;

        // ─── Avatar loading ───────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var keysResult = KeyManager.Instance.GetProviderPublicKeysForAvatarById(
                    id, Core.Enums.ProviderType.LensOASIS);

                if (keysResult.IsError || keysResult.Result == null)
                {
                    OASISErrorHandling.HandleError(ref result,
                        "LensOASIS: No Lens handle or address registered for this avatar GUID. " +
                        "Use LoadAvatarByUsernameAsync(handle) or LoadAvatarByProviderKeyAsync(address) instead.");
                    return result;
                }

                string key = System.Linq.Enumerable.FirstOrDefault(keysResult.Result) ?? string.Empty;
                return await (key.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    ? LoadAvatarByProviderKeyAsync(key, version)
                    : LoadAvatarByUsernameAsync(key, version));
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS.LoadAvatarAsync: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0)
            => LoadAvatarAsync(id, version).Result;

        /// <param name="avatarUsername">Lens handle, e.g. "stani" or full namespaced "lens/stani".</param>
        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                // Lens v3 usernames are "lens/<localName>"; the global namespace is implied by localName alone.
                var handle = avatarUsername.Contains('/') ? avatarUsername[(avatarUsername.LastIndexOf('/') + 1)..] : avatarUsername;

                const string gql = @"
query Account($localName: String!) {
  account(request: { username: { localName: $localName } }) { address owner createdAt username { value localName } metadata { name bio picture } }
}";
                var payload = JsonSerializer.Serialize(new
                {
                    query = gql,
                    variables = new { localName = handle }
                });

                var doc = await PostGraphQlAsync(payload);

                if (doc.RootElement.TryGetProperty("data", out var data)
                    && data.TryGetProperty("account", out var profileEl)
                    && profileEl.ValueKind != JsonValueKind.Null)
                {
                    result.Result = MapProfileToAvatar(profileEl);
                    result.IsError = false;
                    result.Message = $"Avatar loaded from Lens for handle '{handle}'.";
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result,
                        $"LensOASIS: Lens handle '{handle}' not found.");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result,
                    $"LensOASIS.LoadAvatarByUsernameAsync: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0)
            => LoadAvatarByUsernameAsync(avatarUsername, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            OASISErrorHandling.HandleError(ref result,
                "LensOASIS: Email lookup is not supported by Lens Protocol. " +
                "Use LoadAvatarByUsernameAsync(handle) or LoadAvatarByProviderKeyAsync(walletAddress) instead.");
            return await Task.FromResult(result);
        }

        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0)
            => LoadAvatarByEmailAsync(avatarEmail, version).Result;

        /// <param name="providerKey">Lens account address (0x...).</param>
        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                // Query by owner address — returns the default profile for that address
                const string gql = @"
query Account($address: EvmAddress!) {
  account(request: { address: $address }) { address owner createdAt username { value localName } metadata { name bio picture } }
}";
                var payload = JsonSerializer.Serialize(new
                {
                    query = gql,
                    variables = new { address = providerKey }
                });

                var doc = await PostGraphQlAsync(payload);

                if (doc.RootElement.TryGetProperty("data", out var data)
                    && data.TryGetProperty("account", out var profileEl)
                    && profileEl.ValueKind != JsonValueKind.Null)
                {
                    result.Result = MapProfileToAvatar(profileEl);
                    result.IsError = false;
                    result.Message = $"Avatar loaded from Lens for address '{providerKey}'.";
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result,
                        $"LensOASIS: No Lens account found for address '{providerKey}'.");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result,
                    $"LensOASIS.LoadAvatarByProviderKeyAsync: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0)
            => LoadAvatarByProviderKeyAsync(providerKey, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            try
            {
                // The Lens API pages accounts; unbounded score ordering is disabled, so this returns the first page (50) alphabetically.
                const string gql = @"
query Accounts {
  accounts(request: { orderBy: ALPHABETICAL, pageSize: FIFTY }) { items { address owner createdAt username { value localName } metadata { name bio picture } } }
}";
                var doc = await PostGraphQlAsync(@"{ ""query"": """ + gql.Replace("\"", "\\\"").Replace("\n", "\\n") + @""" }");

                var avatars = new List<IAvatar>();
                if (doc.RootElement.TryGetProperty("data", out var data)
                    && data.TryGetProperty("accounts", out var explore)
                    && explore.TryGetProperty("items", out var items))
                {
                    foreach (var profileEl in items.EnumerateArray())
                        avatars.Add(MapProfileToAvatar(profileEl));
                }

                result.Result = avatars;
                result.IsError = false;
                result.Message = $"Loaded {avatars.Count} Lens accounts (first page, alphabetical).";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS.LoadAllAvatarsAsync: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0)
            => LoadAllAvatarsAsync(version).Result;

        // ─── Holon loading ────────────────────────────────────────────────────────

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var pub = id.ToString("N");
                // Lens publication IDs look like 0x01-0x01; try MetaData if GUID was stored there
                OASISErrorHandling.HandleError(ref result,
                    "LensOASIS: LoadHolonAsync by GUID requires the Lens publication ID to be registered. " +
                    "Use LoadHolonAsync(providerKey) with the Lens publication ID (e.g. \"0x01-0x01\") instead.");
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS.LoadHolonAsync: {ex.Message}", ex);
            }
            return await Task.FromResult(result);
        }

        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                const string gql = @"
query Post($id: PostId!) {
  post(request: { post: $id }) { ... on Post { id timestamp author { address username { value } } metadata { __typename ... on TextOnlyMetadata { content } ... on ArticleMetadata { content } ... on ImageMetadata { content } ... on EventMetadata { content position } ... on CheckingInMetadata { content position location } } stats { reactions comments reposts } } }
}";
                var payload = JsonSerializer.Serialize(new
                {
                    query = gql,
                    variables = new { id = providerKey }
                });

                var doc = await PostGraphQlAsync(payload);

                if (doc.RootElement.TryGetProperty("data", out var data)
                    && data.TryGetProperty("post", out var pubEl)
                    && pubEl.ValueKind != JsonValueKind.Null)
                {
                    result.Result = MapPublicationToHolon(pubEl);
                    result.IsError = false;
                    result.Message = $"Holon loaded from Lens for publication '{providerKey}'.";
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result,
                        $"LensOASIS: Publication '{providerKey}' not found on Lens.");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS.LoadHolonAsync(key): {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                // Latest root posts on Lens (first page of 50)
                const string gql = @"
query Posts {
  posts(request: { pageSize: FIFTY, filter: { postTypes: [ROOT] } }) { items { ... on Post { id timestamp author { address username { value } } metadata { __typename ... on TextOnlyMetadata { content } ... on ArticleMetadata { content } ... on ImageMetadata { content } ... on EventMetadata { content position } ... on CheckingInMetadata { content position location } } stats { reactions comments reposts } } } }
}";
                var doc = await PostGraphQlAsync(@"{ ""query"": """ + EscapeGql(gql) + @""" }");

                var holons = new List<IHolon>();
                if (doc.RootElement.TryGetProperty("data", out var data)
                    && data.TryGetProperty("posts", out var explore)
                    && explore.TryGetProperty("items", out var items))
                {
                    foreach (var pubEl in items.EnumerateArray())
                        holons.Add(MapPublicationToHolon(pubEl));
                }

                result.Result = holons;
                result.IsError = false;
                result.Message = $"Loaded {holons.Count} latest Lens posts.";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS.LoadAllHolonsAsync: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadAllHolonsAsync(holonType, loadChildren, recursive, maxChildDepth, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            OASISErrorHandling.HandleError(ref result,
                "LensOASIS: Use LoadHolonsForParentAsync(providerKey) with a Lens profile address to load that profile's posts.");
            return await Task.FromResult(result);
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(id, holonType, loadChildren, recursive, maxChildDepth, version).Result;

        /// <summary>Loads the latest 50 root posts by a Lens account. providerKey = account address.</summary>
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                const string gql = @"
query Posts($author: EvmAddress!) {
  posts(request: { pageSize: FIFTY, filter: { authors: [$author], postTypes: [ROOT] } }) { items { ... on Post { id timestamp author { address username { value } } metadata { __typename ... on TextOnlyMetadata { content } ... on ArticleMetadata { content } ... on ImageMetadata { content } ... on EventMetadata { content position } ... on CheckingInMetadata { content position location } } stats { reactions comments reposts } } } }
}";
                var payload = JsonSerializer.Serialize(new
                {
                    query = gql,
                    variables = new { author = providerKey }
                });

                var doc = await PostGraphQlAsync(payload);
                var holons = new List<IHolon>();

                if (doc.RootElement.TryGetProperty("data", out var data)
                    && data.TryGetProperty("posts", out var pubs)
                    && pubs.TryGetProperty("items", out var items))
                {
                    foreach (var pubEl in items.EnumerateArray())
                        holons.Add(MapPublicationToHolon(pubEl));
                }

                result.Result = holons;
                result.IsError = false;
                result.Message = $"Loaded {holons.Count} posts for Lens profile '{providerKey}'.";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result,
                    $"LensOASIS.LoadHolonsForParentAsync: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string providerKey, HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(providerKey, holonType, loadChildren, recursive, maxChildDepth, version).Result;

        // ─── Save / Delete (write — requires wallet signature via EVM) ────────────

        private OASISResult<T> WriteNotSupported<T>(string entity)
        {
            var result = new OASISResult<T>();
            OASISErrorHandling.HandleError(ref result,
                $"LensOASIS: Writing {entity} to Lens Protocol requires an EVM wallet signature. " +
                "Use CreatePostAsync(profileId, content) to get typed-data for the caller to sign and broadcast, " +
                "or supply an x-access-token JWT (obtained via Challenge+Authenticate) in the constructor.");
            return result;
        }

        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
            => await Task.FromResult(WriteNotSupported<IAvatar>("avatar (profile)"));
        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;

        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatar)
            => await Task.FromResult(WriteNotSupported<IAvatarDetail>("avatar detail"));
        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatar) => SaveAvatarDetailAsync(avatar).Result;

        /// <summary>
        /// Publishes the holon as a public Lens post (or edits the post whose id is its LensOASIS provider key).
        /// The text is uploaded to Grove and is public. Lens completes this without a wallet signature only when the
        /// access token belongs to a signless account manager; otherwise the API's reason is returned as an error.
        /// </summary>
        public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                if (holon == null) { OASISErrorHandling.HandleError(ref result, "LensOASIS: No holon to save."); return result; }
                if (!_hasAccessToken) { OASISErrorHandling.HandleError(ref result, "LensOASIS: Saving a post needs a Lens access token (constructor accessToken)."); return result; }

                var text = !string.IsNullOrEmpty(holon.Description) ? holon.Description : holon.Name;
                if (string.IsNullOrEmpty(text)) { OASISErrorHandling.HandleError(ref result, "LensOASIS: A post needs text in Description or Name."); return result; }

                var contentUri = await UploadPostMetadataAsync(text);
                holon.ProviderUniqueStorageKey.TryGetValue(Core.Enums.ProviderType.LensOASIS, out var postId);
                bool edit = !string.IsNullOrEmpty(postId);

                var request = new Dictionary<string, object> { ["contentUri"] = contentUri };
                if (edit) request["post"] = postId;

                var hash = await SubmitPostOperationAsync(edit ? "editPost" : "post", edit ? "EditPostRequest" : "CreatePostRequest", "PostResponse", request);
                holon.MetaData["LensTxHash"] = hash;
                holon.MetaData["LensContentUri"] = contentUri;

                if (!edit)
                {
                    var id = await FindPostIdByTxHashAsync(hash);
                    if (id == null)
                    {
                        OASISErrorHandling.HandleError(ref result, $"LensOASIS: The post was submitted (transaction {hash}) but Lens has not indexed it yet, so its id is unknown. Do not post it again.");
                        return result;
                    }
                    holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.LensOASIS] = id;
                }

                result.Result = holon;
                result.IsSaved = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS.SaveHolonAsync: {ex.Message}", ex);
            }
            return result;
        }
        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var saved = new List<IHolon>();
            var errors = new List<string>();
            foreach (var holon in holons ?? Enumerable.Empty<IHolon>())
            {
                var one = await SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider);
                if (!one.IsError) { saved.Add(one.Result); continue; }
                errors.Add(one.Message);
                if (!continueOnError) break;
            }
            result.Result = saved;
            if (errors.Count > 0)
                OASISErrorHandling.HandleError(ref result, $"LensOASIS: {errors.Count} holon(s) not saved: {string.Join("; ", errors)}");
            return result;
        }
        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
            => await Task.FromResult(WriteNotSupported<bool>("avatar"));
        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;

        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true)
            => await Task.FromResult(WriteNotSupported<bool>("avatar"));
        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true) => DeleteAvatarByEmailAsync(avatarEmail, softDelete).Result;

        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true)
            => await Task.FromResult(WriteNotSupported<bool>("avatar"));
        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true) => DeleteAvatarByUsernameAsync(avatarUsername, softDelete).Result;

        public async Task<OASISResult<bool>> DeleteHolonSoftAsync(Guid id, bool softDelete = true)
            => await Task.FromResult(WriteNotSupported<bool>("holon"));
        public OASISResult<bool> DeleteHolonSoft(Guid id, bool softDelete = true) => DeleteHolonSoftAsync(id, softDelete).Result;

        /// <summary>Deletes a Lens post. Lens keeps the post and marks it deleted, so only soft delete exists.</summary>
        public async Task<OASISResult<bool>> DeleteHolonSoftAsync(string providerKey, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                if (!softDelete) { OASISErrorHandling.HandleError(ref result, "LensOASIS: Lens posts cannot be hard deleted."); return result; }
                if (string.IsNullOrEmpty(providerKey)) { OASISErrorHandling.HandleError(ref result, "LensOASIS: A post id is required."); return result; }
                if (!_hasAccessToken) { OASISErrorHandling.HandleError(ref result, "LensOASIS: Deleting a post needs a Lens access token (constructor accessToken)."); return result; }

                await SubmitPostOperationAsync("deletePost", "DeletePostRequest", "DeletePostResponse",
                    new Dictionary<string, object> { ["post"] = providerKey });
                result.Result = true;
                result.IsSaved = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS.DeleteHolonSoftAsync: {ex.Message}", ex);
            }
            return result;
        }
        public OASISResult<bool> DeleteHolonSoft(string providerKey, bool softDelete = true) => DeleteHolonSoftAsync(providerKey, softDelete).Result;

        // ─── Lens-specific write operations ──────────────────────────────────────

        /// <summary>
        /// Creates a Lens Protocol post. Returns the typed-data JSON that the caller must sign
        /// with their EVM wallet and then broadcast using the BroadcastOnchainRequest mutation.
        /// Requires the constructor access token (x-access-token) to be set.
        /// </summary>
        /// <param name="profileId">Lens profile ID (e.g. "0x01") owning the post.</param>
        /// <param name="content">Text content of the post.</param>
        public async Task<OASISResult<string>> CreatePostAsync(string profileId, string content)
        {
            var result = new OASISResult<string>();
            try
            {
                // Lens v2 post creation: OnchainPostRequest with TextOnlyMetadataV3
                const string mutation = @"
mutation Post($request: OnchainPostRequest!) {
  post(request: $request) {
    ... on RelaySuccess { txHash txId }
    ... on LensProfileManagerRelayError { reason }
  }
}";
                var payload = JsonSerializer.Serialize(new
                {
                    query = mutation,
                    variables = new
                    {
                        request = new
                        {
                            contentURI = $"data:application/json,{{\"$schema\":\"https://json-schemas.lens.dev/publications/text-only/3.0.0.json\",\"lens\":{{\"id\":\"{Guid.NewGuid()}\",\"content\":\"{EscapeJson(content)}\",\"appId\":\"OASISNetwork\",\"locale\":\"en\",\"mainContentFocus\":\"TEXT_ONLY\"}}}}",
                        }
                    }
                });

                var doc = await PostGraphQlAsync(payload);

                if (doc.RootElement.TryGetProperty("data", out var data)
                    && data.TryGetProperty("post", out var postEl))
                {
                    if (postEl.TryGetProperty("txHash", out var txHash))
                    {
                        result.Result = txHash.GetString();
                        result.IsError = false;
                        result.Message = $"Lens post created. TxHash={result.Result}";
                    }
                    else if (postEl.TryGetProperty("reason", out var reason))
                    {
                        OASISErrorHandling.HandleError(ref result,
                            $"LensOASIS: Post creation failed — {reason.GetString()}");
                    }
                    else
                    {
                        result.Result = doc.RootElement.GetRawText();
                        result.IsError = false;
                        result.Message = "Lens post queued. Check response for typed-data to sign.";
                    }
                }
                else if (doc.RootElement.TryGetProperty("errors", out var errors))
                {
                    OASISErrorHandling.HandleError(ref result,
                        $"LensOASIS: GraphQL error creating post: {errors.GetRawText()}");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS.CreatePostAsync: {ex.Message}", ex);
            }
            return result;
        }

        // ─── Search ──────────────────────────────────────────────────────────────



        // ─── Export ──────────────────────────────────────────────────────────────

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid id, int version = 0)
        {
            var keysResult = KeyManager.Instance.GetProviderPublicKeysForAvatarById(id, Core.Enums.ProviderType.LensOASIS);
            var key = (!keysResult.IsError && keysResult.Result != null)
                ? System.Linq.Enumerable.FirstOrDefault(keysResult.Result) ?? string.Empty
                : string.Empty;
            return await LoadHolonsForParentAsync(key);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid id, int version = 0)
            => ExportAllDataForAvatarByIdAsync(id, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
        {
            var avatarResult = await LoadAvatarByUsernameAsync(avatarUsername, version);
            if (avatarResult.IsError || avatarResult.Result == null)
            {
                var err = new OASISResult<IEnumerable<IHolon>>();
                OASISErrorHandling.HandleError(ref err, avatarResult.Message);
                return err;
            }
            var provKey = avatarResult.Result.MetaData.ContainsKey("LensProfileId")
                ? avatarResult.Result.MetaData["LensProfileId"]?.ToString() ?? string.Empty
                : string.Empty;
            return await LoadHolonsForParentAsync(provKey);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0)
            => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            OASISErrorHandling.HandleError(ref result, "LensOASIS: Email lookup not supported.");
            return await Task.FromResult(result);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmail, int version = 0)
            => ExportAllDataForAvatarByEmailAsync(avatarEmail, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0)
            => await LoadAllHolonsAsync();

        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0)
            => ExportAllAsync(version).Result;

        // ─── Private helpers ──────────────────────────────────────────────────────

        private async Task<string> UploadPostMetadataAsync(string text)
        {
            var metadata = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["$schema"] = "https://json-schemas.lens.dev/posts/text-only/3.0.0.json",
                ["lens"] = new { id = Guid.NewGuid().ToString(), content = text, locale = "en", mainContentFocus = "TEXT_ONLY" }
            });
            var response = await _httpClient.PostAsync(GroveUploadEndpoint, new StringContent(metadata, Encoding.UTF8, "application/json"));
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement[0] : doc.RootElement;
            return Str(root, "uri") ?? throw new InvalidOperationException("Grove returned no content URI.");
        }

        /// <summary>Runs a post mutation and returns its transaction hash, or throws with the API's reason.</summary>
        private async Task<string> SubmitPostOperationAsync(string name, string requestType, string responseType, object request)
        {
            var query = $"mutation Op($request: {requestType}!) {{ {name}(request: $request) {{ __typename ... on {responseType} {{ hash }} " +
                        "... on SponsoredTransactionRequest { reason } ... on SelfFundedTransactionRequest { reason } ... on TransactionWillFail { reason } } }";
            using var doc = await PostGraphQlAsync(JsonSerializer.Serialize(new { query, variables = new { request } }));
            if (doc.RootElement.TryGetProperty("errors", out var errors))
                throw new InvalidOperationException(errors.GetRawText());
            var outcome = doc.RootElement.GetProperty("data").GetProperty(name);
            return Str(outcome, "hash") ?? throw new InvalidOperationException(
                $"Lens did not perform the {name}: {Str(outcome, "__typename")} {Str(outcome, "reason")} (a wallet signature or funding is needed).");
        }

        private async Task<string> FindPostIdByTxHashAsync(string hash)
        {
            const string query = "query Post($request: PostRequest!) { post(request: $request) { ... on Post { id } } }";
            for (int attempt = 0; attempt < 10; attempt++)
            {
                using var doc = await PostGraphQlAsync(JsonSerializer.Serialize(new { query, variables = new { request = new { txHash = hash } } }));
                if (doc.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("post", out var post)
                    && Str(post, "id") is string id)
                    return id;
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
            return null;
        }

        private async Task<JsonDocument> PostGraphQlAsync(string jsonPayload)
        {
            var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
            var response = await _httpClient.PostAsync(GraphQlEndpoint, content);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            return JsonDocument.Parse(json);
        }

        private static string Str(JsonElement e, string name)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        /// <summary>Maps a Lens v3 Account (address, owner, createdAt, username, metadata).</summary>
        internal static Avatar MapProfileToAvatar(JsonElement account)
        {
            var avatar = new Avatar();
            string address = Str(account, "address") ?? string.Empty;
            avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.LensOASIS] = address;
            if (account.TryGetProperty("username", out var username) && username.ValueKind == JsonValueKind.Object)
            {
                avatar.Username = Str(username, "localName") ?? string.Empty;
                avatar.MetaData["LensHandle"] = Str(username, "value") ?? string.Empty;
            }
            if (account.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
            {
                avatar.FirstName = Str(meta, "name") ?? string.Empty;
                avatar.Description = Str(meta, "bio") ?? string.Empty;
                if (Str(meta, "picture") is string pic) avatar.MetaData["LensPictureUrl"] = pic;
            }
            if (Str(account, "owner") is string owner) avatar.MetaData["OwnerAddress"] = owner;
            if (Str(account, "createdAt") is string created) avatar.MetaData["CreatedAt"] = created;
            avatar.MetaData["LensAccountAddress"] = address;
            avatar.MetaData["Provider"] = "LensOASIS";
            return avatar;
        }

        /// <summary>
        /// Maps a Lens v3 Post. Event and check-in posts carry a geo URI position ("geo:lat,lng"), which becomes
        /// Latitude/Longitude metadata for GetHolonsNearMe.
        /// </summary>
        internal static Holon MapPublicationToHolon(JsonElement post)
        {
            var holon = new Holon();
            string id = Str(post, "id") ?? string.Empty;
            holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.LensOASIS] = id;
            string content = string.Empty;
            if (post.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
            {
                content = Str(meta, "content") ?? string.Empty;
                if (Str(meta, "__typename") is string kind) holon.MetaData["LensMetadataType"] = kind;
                if (Str(meta, "location") is string location) holon.MetaData["Location"] = location;
                if (TryParseGeoUri(Str(meta, "position"), out var lat, out var lng))
                {
                    holon.MetaData["Latitude"] = lat;
                    holon.MetaData["Longitude"] = lng;
                }
            }
            holon.Name = content.Length > 80 ? content[..80] : content;
            holon.Description = content;
            if (post.TryGetProperty("author", out var author) && author.ValueKind == JsonValueKind.Object)
            {
                if (Str(author, "address") is string addr) holon.MetaData["AuthorAddress"] = addr;
                if (author.TryGetProperty("username", out var un) && Str(un, "value") is string handle) holon.MetaData["AuthorHandle"] = handle;
            }
            if (Str(post, "timestamp") is string ts) holon.MetaData["CreatedAt"] = ts;
            if (post.TryGetProperty("stats", out var stats) && stats.ValueKind == JsonValueKind.Object)
                foreach (var (field, key) in new[] { ("reactions", "Reactions"), ("comments", "Comments"), ("reposts", "Reposts") })
                    if (stats.TryGetProperty(field, out var n) && n.ValueKind == JsonValueKind.Number) holon.MetaData[key] = n.GetInt64();
            holon.MetaData["LensPostId"] = id;
            holon.MetaData["Provider"] = "LensOASIS";
            return holon;
        }

        /// <summary>RFC 5870 geo URI ("geo:lat,lng[,alt][;params]") to decimal degrees.</summary>
        internal static bool TryParseGeoUri(string uri, out double lat, out double lng)
        {
            lat = lng = 0;
            if (string.IsNullOrWhiteSpace(uri) || !uri.StartsWith("geo:", StringComparison.OrdinalIgnoreCase)) return false;
            var coords = uri[4..].Split(';')[0].Split(',');
            return coords.Length >= 2
                && double.TryParse(coords[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lat)
                && double.TryParse(coords[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lng)
                && lat is >= -90 and <= 90 && lng is >= -180 and <= 180;
        }

        private static string EscapeGql(string gql)
            => gql.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");

        private static string EscapeJson(string s)
            => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");

        // ─── Remaining IOASISStorageProvider surface ─────────────────────────────

        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true)
            => DeleteAvatarAsync(providerKey, softDelete).GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            var avatar = await LoadAvatarByProviderKeyAsync(providerKey);
            if (avatar.IsError || avatar.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, avatar.Message);
                return result;
            }
            return await DeleteAvatarAsync(avatar.Result.Id, softDelete);
        }

        public override OASISResult<IHolon> DeleteHolon(Guid id)
            => DeleteHolonAsync(id).GetAwaiter().GetResult();

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id)
        {
            var result = new OASISResult<IHolon>();
            var loaded = await LoadHolonAsync(id);
            if (loaded.IsError || loaded.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, loaded.Message);
                return result;
            }

            var deleted = await DeleteHolonSoftAsync(id, true);
            if (deleted.IsError)
                OASISErrorHandling.HandleError(ref result, deleted.Message);
            else
                result.Result = loaded.Result;

            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var all = await LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
            if (all.IsError || all.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, all.Message);
                return result;
            }

            var matches = new List<IHolon>();
            foreach (var holon in all.Result)
            {
                if (holon.MetaData != null
                    && holon.MetaData.TryGetValue(metaKey, out var value)
                    && value?.ToString() == metaValue)
                    matches.Add(holon);
            }

            result.Result = matches;
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var all = await LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
            if (all.IsError || all.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, all.Message);
                return result;
            }

            if (metaKeyValuePairs == null || metaKeyValuePairs.Count == 0)
            {
                result.Result = new List<IHolon>(all.Result);
                return result;
            }

            var matches = new List<IHolon>();
            foreach (var holon in all.Result)
            {
                if (holon.MetaData == null) continue;

                var matched = 0;
                foreach (var pair in metaKeyValuePairs)
                {
                    if (holon.MetaData.TryGetValue(pair.Key, out var value) && value?.ToString() == pair.Value)
                        matched++;
                }

                var isMatch = metaKeyValuePairMatchMode == MetaKeyValuePairMatchMode.All
                    ? matched == metaKeyValuePairs.Count
                    : matched > 0;

                if (isMatch) matches.Add(holon);
            }

            result.Result = matches;
            return result;
        }

        public override OASISResult<bool> Import(IEnumerable<IHolon> holons)
            => ImportAsync(holons).GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        {
            var result = new OASISResult<bool>();
            var saved = await SaveHolonsAsync(holons);
            if (saved.IsError)
                OASISErrorHandling.HandleError(ref result, saved.Message);
            else
                result.Result = true;
            return result;
        }

        // ─── Search ──────────────────────────────────────────────────────────────

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        {
            var result = new OASISResult<ISearchResults>();
            var searchResults = new SearchResults();

            try
            {
                var groups = searchParams?.SearchGroups ?? new List<ISearchGroupBase>();
                var wantAvatars = groups.Count == 0 || groups.Exists(g => g.SearchAvatars);
                var wantHolons = groups.Count == 0 || groups.Exists(g => g.SearchHolons);

                var matchedAvatars = new Dictionary<Guid, IAvatar>();
                var matchedHolons = new Dictionary<Guid, IHolon>();

                // ── Avatars ──────────────────────────────────────────────────
                if (wantAvatars)
                {
                    var avatars = await LoadAllAvatarsAsync(version);
                    if (avatars.IsError && !continueOnError)
                    {
                        OASISErrorHandling.HandleError(ref result, avatars.Message);
                        return result;
                    }

                    foreach (var avatar in avatars.Result ?? new List<IAvatar>())
                    {
                        if (avatar == null) continue;
                        if (searchParams != null && searchParams.SearchOnlyForCurrentAvatar
                            && searchParams.AvatarId != Guid.Empty && avatar.Id != searchParams.AvatarId)
                            continue;

                        if (groups.Count == 0 || AvatarMatchesAnyGroup(avatar, groups))
                            matchedAvatars[avatar.Id] = avatar;
                    }
                }

                // ── Holons ───────────────────────────────────────────────────
                if (wantHolons)
                {
                    var holons = await LoadAllHolonsAsync(HolonType.All, loadChildren, recursive, maxChildDepth, 0, continueOnError, false, version);
                    if (holons.IsError && !continueOnError)
                    {
                        OASISErrorHandling.HandleError(ref result, holons.Message);
                        return result;
                    }

                    foreach (var holon in holons.Result ?? new List<IHolon>())
                    {
                        if (holon == null) continue;

                        if (searchParams != null)
                        {
                            if (searchParams.SearchOnlyForCurrentAvatar && searchParams.AvatarId != Guid.Empty
                                && holon.CreatedByAvatarId != searchParams.AvatarId)
                                continue;

                            if (searchParams.ParentId != Guid.Empty && holon.ParentHolonId != searchParams.ParentId)
                                continue;

                            if (!MetaDataMatches(holon, searchParams.FilterByMetaData, searchParams.MetaKeyValuePairMatchMode))
                                continue;
                        }

                        if (groups.Count == 0 || HolonMatchesAnyGroup(holon, groups))
                            matchedHolons[holon.Id] = holon;
                    }
                }

                searchResults.SearchResultAvatars = new List<IAvatar>(matchedAvatars.Values);
                searchResults.SearchResultHolons = new List<IHolon>(matchedHolons.Values);
                searchResults.NumberOfResults = searchResults.SearchResultAvatars.Count + searchResults.SearchResultHolons.Count;

                result.Result = searchResults;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"LensOASIS: SearchAsync failed: {ex.Message}");
            }

            return result;
        }

        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
            => SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).GetAwaiter().GetResult();

        private static bool Contains(string source, string query)
            => !string.IsNullOrEmpty(source) && source.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool MetaDataMatches(IHolon holon, Dictionary<string, string> filter, MetaKeyValuePairMatchMode mode)
        {
            if (filter == null || filter.Count == 0) return true;
            if (holon.MetaData == null) return false;

            var matched = 0;
            foreach (var pair in filter)
            {
                if (holon.MetaData.TryGetValue(pair.Key, out var value) && value?.ToString() == pair.Value)
                    matched++;
            }

            return mode == MetaKeyValuePairMatchMode.All ? matched == filter.Count : matched > 0;
        }

        private static bool AvatarMatchesAnyGroup(IAvatar avatar, List<ISearchGroupBase> groups)
        {
            foreach (var group in groups)
            {
                if (!group.SearchAvatars) continue;

                var text = group as ISearchTextGroup;
                var query = text?.SearchQuery;
                if (string.IsNullOrWhiteSpace(query)) return true;

                var p = group.AvatarSearchParams;

                // No field flags set - match the natural identity fields.
                if (p == null)
                {
                    if (Contains(avatar.Username, query) || Contains(avatar.Email, query)
                        || Contains(avatar.FirstName, query) || Contains(avatar.LastName, query))
                        return true;
                    continue;
                }

                if (p.Username && Contains(avatar.Username, query)) return true;
                if (p.Email && Contains(avatar.Email, query)) return true;
                if (p.FirstName && Contains(avatar.FirstName, query)) return true;
                if (p.LastName && Contains(avatar.LastName, query)) return true;
                if (p.Title && Contains(avatar.Title, query)) return true;
                if (p.AvatarId && Contains(avatar.Id.ToString(), query)) return true;
                if (text != null && text.SearchIds && Contains(avatar.Id.ToString(), query)) return true;

                if (text != null && text.SearchProviderKeys && avatar.ProviderUniqueStorageKey != null)
                {
                    foreach (var key in avatar.ProviderUniqueStorageKey.Values)
                        if (Contains(key, query)) return true;
                }

                // Flags present but none of them matched a searchable field - fall
                // back to identity fields so a query is never silently dropped.
                if (!p.Username && !p.Email && !p.FirstName && !p.LastName && !p.Title && !p.AvatarId)
                {
                    if (Contains(avatar.Username, query) || Contains(avatar.Email, query))
                        return true;
                }
            }

            return false;
        }

        private static bool HolonMatchesAnyGroup(IHolon holon, List<ISearchGroupBase> groups)
        {
            foreach (var group in groups)
            {
                if (!group.SearchHolons) continue;

                if (group.HolonType != HolonType.All && holon.HolonType != group.HolonType)
                    continue;

                var text = group as ISearchTextGroup;
                var query = text?.SearchQuery;
                if (string.IsNullOrWhiteSpace(query)) return true;

                var p = group.HolonSearchParams;

                if (p == null)
                {
                    if (Contains(holon.Name, query) || Contains(holon.Description, query))
                        return true;
                    continue;
                }

                if (p.Name && Contains(holon.Name, query)) return true;
                if (p.Description && Contains(holon.Description, query)) return true;
                if (text != null && text.SearchIds && Contains(holon.Id.ToString(), query)) return true;

                if (p.MetaData && holon.MetaData != null)
                {
                    foreach (var kvp in holon.MetaData)
                        if (Contains(kvp.Key, query) || Contains(kvp.Value?.ToString(), query)) return true;
                }

                if ((p.ProviderUniqueStorageKey || (text != null && text.SearchProviderKeys))
                    && holon.ProviderUniqueStorageKey != null)
                {
                    foreach (var key in holon.ProviderUniqueStorageKey.Values)
                        if (Contains(key, query)) return true;
                }

                if (!p.Name && !p.Description && !p.MetaData && !p.ProviderUniqueStorageKey)
                {
                    if (Contains(holon.Name, query) || Contains(holon.Description, query))
                        return true;
                }
            }

            return false;
        }


        // ─── Avatar details ──────────────────────────────────────────────────────
        // A Lens profile carries the same data an OASIS AvatarDetail holds, so the
        // detail loaders reuse the avatar fetch paths and re-project the profile.

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            var avatar = await LoadAvatarAsync(id, version);
            if (avatar.IsError || avatar.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, avatar.Message);
                return result;
            }
            result.Result = MapAvatarToDetail(avatar.Result);
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0)
            => LoadAvatarDetailAsync(id, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            var avatar = await LoadAvatarByUsernameAsync(avatarUsername, version);
            if (avatar.IsError || avatar.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, avatar.Message);
                return result;
            }
            result.Result = MapAvatarToDetail(avatar.Result);
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0)
            => LoadAvatarDetailByUsernameAsync(avatarUsername, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            var avatar = await LoadAvatarByEmailAsync(avatarEmail, version);
            if (avatar.IsError || avatar.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, avatar.Message);
                return result;
            }
            result.Result = MapAvatarToDetail(avatar.Result);
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0)
            => LoadAvatarDetailByEmailAsync(avatarEmail, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatarDetail>>();
            var avatars = await LoadAllAvatarsAsync(version);
            if (avatars.IsError || avatars.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, avatars.Message);
                return result;
            }

            var details = new List<IAvatarDetail>();
            foreach (var avatar in avatars.Result)
            {
                if (avatar != null)
                    details.Add(MapAvatarToDetail(avatar));
            }

            result.Result = details;
            return result;
        }

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0)
            => LoadAllAvatarDetailsAsync(version).GetAwaiter().GetResult();

        /// <summary>
        /// Projects a Lens-sourced Avatar onto an AvatarDetail, carrying across the
        /// profile fields Lens exposes (display name, bio, image, follower stats).
        /// </summary>
        private static AvatarDetail MapAvatarToDetail(IAvatar avatar)
        {
            var detail = new AvatarDetail
            {
                Id = avatar.Id,
                Username = avatar.Username,
                Email = avatar.Email,
                Portrait = avatar.MetaData != null && avatar.MetaData.TryGetValue("LensPictureUrl", out var __pic) ? __pic?.ToString() ?? string.Empty : string.Empty,
            };

            if (avatar.MetaData != null)
            {
                foreach (var kvp in avatar.MetaData)
                    detail.MetaData[kvp.Key] = kvp.Value;
            }

            return detail;
        }

        // ─── Delete holon by provider key ────────────────────────────────────────
        // The Lens provider key is the publication id; resolve it then delegate to
        // the id-based delete so the same write-policy check applies.

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey)
        {
            var result = new OASISResult<IHolon>();
            var holon = await LoadHolonAsync(providerKey);
            if (holon.IsError || holon.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, holon.Message);
                return result;
            }
            return await DeleteHolonAsync(holon.Result.Id);
        }

        public override OASISResult<IHolon> DeleteHolon(string providerKey)
            => DeleteHolonAsync(providerKey).GetAwaiter().GetResult();


        // ─── IOASISNETProvider ───────────────────────────────────────────────────
        // Lens Protocol profiles and publications carry no geolocation data, so
        // there is nothing to resolve a proximity query against.

        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
        static bool Near(System.Collections.Generic.IDictionary<string, object> md, long la, long lo, int rad)
            => md != null && md.TryGetValue("Latitude", out var x) && md.TryGetValue("Longitude", out var y)
               && double.TryParse(x?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a)
               && double.TryParse(y?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b)
               && NextGenSoftware.OASIS.API.Core.Helpers.GeoHelper.CalculateDistance(la / 1e6d, lo / 1e6d, a, b) <= rad;
            var all = LoadAllAvatars();
            if (all.IsError || all.Result == null) { OASISErrorHandling.HandleError(ref result, $"Error loading avatars: {all.Message}", all.Exception); return result; }
            var nearby = new List<IAvatar>();
            foreach (var avatar in all.Result) if (Near(avatar?.MetaData, geoLat, geoLong, radiusInMeters)) nearby.Add(avatar);
            result.Result = nearby;
            return result;
        }

        /// <summary>Latest Lens root posts whose geo URI position (event and check-in posts) is within the radius.</summary>
        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, HolonType holonType)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var all = LoadAllHolons(holonType);
            if (all.IsError || all.Result == null) { OASISErrorHandling.HandleError(ref result, $"Error loading Lens posts: {all.Message}", all.Exception); return result; }
            result.Result = all.Result.Where(h => h.MetaData.TryGetValue("Latitude", out var la) && h.MetaData.TryGetValue("Longitude", out var lo)
                && NextGenSoftware.OASIS.API.Core.Helpers.GeoHelper.CalculateDistance(geoLat / 1e6d, geoLong / 1e6d, (double)la, (double)lo) <= radiusInMeters).ToList();
            return result;
        }

    }
}

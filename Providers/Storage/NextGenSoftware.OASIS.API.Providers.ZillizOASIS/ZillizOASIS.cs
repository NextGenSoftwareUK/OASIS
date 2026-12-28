using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.ZillizOASIS
{
    /// <summary>
    /// OASIS provider for Zilliz — vector database via Zilliz REST API v2.
    ///
    /// Zilliz Cloud uses the Milvus REST v2 storage protocol. Collections must be explicitly provisioned.
    ///
    /// Collections: oasis_avatars, oasis_avatar_details, oasis_holons
    /// Each row: id (VARCHAR pk), doc (VARCHAR JSON blob), username, email,
    /// parent_holon_id, plus the required two-component storage vector (not semantic embeddings).
    ///
    /// Create:  POST {base}/v2/vectordb/collections/create
    /// Upsert:  POST {base}/v2/vectordb/entities/upsert
    /// Get:     POST {base}/v2/vectordb/entities/get     { collectionName, id }
    /// Query:   POST {base}/v2/vectordb/entities/query   { collectionName, filter }
    /// Delete:  POST {base}/v2/vectordb/entities/delete  { collectionName, filter }
    /// Auth:    Authorization: Bearer {token}
    /// </summary>
    public partial class ZillizOASIS : OASISStorageProviderBase, IOASISDBStorageProvider
    {
        /// <summary>
        /// Historical Holon writes reject when enabled; no revision history is stored.
        /// </summary>
        public bool IsVersionControlEnabled { get; set; }

        private readonly HttpClient _http;
        private readonly string _baseUrl;

        private const string CollAvatars = "oasis_avatars";
        private const string CollAvatarDetails = "oasis_avatar_details";
        private const string CollHolons = "oasis_holons";

        public ZillizOASIS(string clusterEndpoint, string apiKey) : this(new HttpClient(), clusterEndpoint, apiKey) { }

        // Supply a dedicated client; it remains caller-owned.
        public ZillizOASIS(HttpClient client, string baseUrl, string? token = null)
        {
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var endpoint) || (endpoint.Scheme != "https" && !(endpoint.IsLoopback && endpoint.Scheme == "http")) || !string.IsNullOrEmpty(endpoint.UserInfo) || !string.IsNullOrEmpty(endpoint.Fragment) || !string.IsNullOrEmpty(endpoint.Query))
                throw new ArgumentException("An HTTPS cluster endpoint (or explicit loopback HTTP fixture) is required.", nameof(baseUrl));
            if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("A cluster access token is required.", nameof(token));
            _baseUrl = endpoint.AbsoluteUri.TrimEnd('/');
            ProviderName = "ZillizOASIS";
            ProviderDescription = "Zilliz REST v2 provider with canonical stored JSON payloads.";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.ZillizOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);

            _http = client ?? throw new ArgumentNullException(nameof(client));
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (!string.IsNullOrEmpty(token))
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            var result = new OASISResult<bool>();
            try
            {
                IsProviderActivated = false;
                foreach (var c in new[] { CollAvatars, CollAvatarDetails, CollHolons })
                    await EnsureCollectionAsync(c);
                IsProviderActivated = true;
                result.Result = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: ActivateProviderAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<bool> ActivateProvider()
            => ActivateProviderAsync().GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            var result = new OASISResult<bool>();
            IsProviderActivated = false;
            result.Result = true;
            return await Task.FromResult(result);
        }

        public override OASISResult<bool> DeActivateProvider()
            => DeActivateProviderAsync().GetAwaiter().GetResult();

        // ─── Avatars ────────────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var doc = await GetDocAsync<Avatar>(CollAvatars, id.ToString());
                if (doc == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: Avatar {id} not found.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                }
                else if (doc.IsDeleted)
                {
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: Avatar {id} has been deleted.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                }
                else
                {
                    result.Result = doc;
                    result.IsLoaded = true;
                    result.LoadedCount = 1;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAvatarAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0)
            => LoadAvatarAsync(id, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var doc = await FindOneAsync<Avatar>(CollAvatars, "Username", username);
                if (doc == null || doc.IsDeleted)
                    { OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: Avatar with username '{username}' not found."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; }
                else
                {
                    result.Result = doc;
                    result.IsLoaded = true;
                    result.LoadedCount = 1;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAvatarByUsernameAsync failed: {ex.Message}"); result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
            }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByUsername(string username, int version = 0)
            => LoadAvatarByUsernameAsync(username, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string email, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var doc = await FindOneAsync<Avatar>(CollAvatars, "Email", email);
                if (doc == null || doc.IsDeleted)
                    { OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: Avatar with email '{email}' not found."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; }
                else
                {
                    result.Result = doc;
                    result.IsLoaded = true;
                    result.LoadedCount = 1;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAvatarByEmailAsync failed: {ex.Message}"); result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
            }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByEmail(string email, int version = 0)
            => LoadAvatarByEmailAsync(email, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            try
            {
                var docs = await GetAllDocsAsync<Avatar>(CollAvatars);
                var rows = docs.FindAll(a => !a.IsDeleted);
                result.Result = rows;
                result.IsLoaded = true;
                result.LoadedCount = rows.Count;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAllAvatarsAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0)
            => LoadAllAvatarsAsync(version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                if (avatar.Id == Guid.Empty)
                    avatar.Id = Guid.NewGuid();
                await UpsertDocAsync(CollAvatars, avatar.Id.ToString(), avatar);
                result.Result = avatar;
                result.IsSaved = true;
                result.SavedCount = 1;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: SaveAvatarAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar)
            => SaveAvatarAsync(avatar).GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                var avatar = await GetDocAsync<Avatar>(CollAvatars, id.ToString("D"));
                if (avatar == null || (softDelete && avatar.IsDeleted))
                {
                    result.IsError = true;
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                    result.Message = $"ZillizOASIS: No avatar to delete for ID '{id}'.";
                    return result;
                }
                if (softDelete)
                {
                    avatar.DeletedDate = DateTime.UtcNow;
                    await UpsertDocAsync(CollAvatars, id.ToString("D"), avatar);
                }
                else
                {
                    await DeleteDocAsync(CollAvatarDetails, id.ToString("D"));
                    await DeleteDocAsync(CollAvatars, id.ToString("D"));
                }
                result.Result = true;
                result.IsDeleted = true;
                result.DeletedCount = 1;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: DeleteAvatarAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true)
            => DeleteAvatarAsync(id, softDelete).GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string username, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                var avatar = await FindOneAsync<Avatar>(CollAvatars, "Username", username);
                if (avatar == null)
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: Avatar '{username}' not found.");
                else
                    return await DeleteAvatarAsync(avatar.Id, softDelete);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: DeleteAvatarByUsernameAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<bool> DeleteAvatarByUsername(string username, bool softDelete = true)
            => DeleteAvatarByUsernameAsync(username, softDelete).GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string email, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                var avatar = await FindOneAsync<Avatar>(CollAvatars, "Email", email);
                if (avatar == null)
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: Avatar with email '{email}' not found.");
                else
                    return await DeleteAvatarAsync(avatar.Id, softDelete);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: DeleteAvatarByEmailAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<bool> DeleteAvatarByEmail(string email, bool softDelete = true)
            => DeleteAvatarByEmailAsync(email, softDelete).GetAwaiter().GetResult();

        // ─── AvatarDetails ──────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var doc = await GetDocAsync<AvatarDetail>(CollAvatarDetails, id.ToString());
                if (doc == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: AvatarDetail {id} not found.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                }
                else
                {
                    result.Result = doc;
                    result.IsLoaded = true;
                    result.LoadedCount = 1;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAvatarDetailAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0)
            => LoadAvatarDetailAsync(id, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var doc = await FindOneAsync<AvatarDetail>(CollAvatarDetails, "Username", username);
                if (doc == null)
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: AvatarDetail '{username}' not found.");
                else
                {
                    result.Result = doc;
                    result.IsLoaded = true;
                    result.LoadedCount = 1;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAvatarDetailByUsernameAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string username, int version = 0)
            => LoadAvatarDetailByUsernameAsync(username, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string email, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var doc = await FindOneAsync<AvatarDetail>(CollAvatarDetails, "Email", email);
                if (doc == null)
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: AvatarDetail '{email}' not found.");
                else
                {
                    result.Result = doc;
                    result.IsLoaded = true;
                    result.LoadedCount = 1;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAvatarDetailByEmailAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string email, int version = 0)
            => LoadAvatarDetailByEmailAsync(email, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatarDetail>>();
            try
            {
                var docs = await GetAllDocsAsync<AvatarDetail>(CollAvatarDetails);
                result.Result = docs;
                result.IsLoaded = true;
                result.LoadedCount = docs.Count;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAllAvatarDetailsAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0)
            => LoadAllAvatarDetailsAsync(version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail detail)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                if (detail.Id == Guid.Empty)
                    detail.Id = Guid.NewGuid();
                await UpsertDocAsync(CollAvatarDetails, detail.Id.ToString(), detail);
                result.Result = detail;
                result.IsSaved = true;
                result.SavedCount = 1;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: SaveAvatarDetailAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail detail)
            => SaveAvatarDetailAsync(detail).GetAwaiter().GetResult();

        // ─── Holons ─────────────────────────────────────────────────────────────

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var doc = await GetDocAsync<Holon>(CollHolons, id.ToString());
                if (doc == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: Holon {id} not found.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                }
                else if (doc.IsDeleted)
                {
                    OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: Holon {id} has been deleted.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                }
                else
                {
                    result.Result = doc;
                    result.IsLoaded = true;
                    result.LoadedCount = 1;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadHolonAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var all = await FindAllAsync<Holon>(CollHolons, "ParentHolonId", id.ToString());
                var rows = all.FindAll(h => !h.IsDeleted);
                result.Result = rows;
                result.IsLoaded = true;
                result.LoadedCount = rows.Count;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadHolonsForParentAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(id, holonType, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var docs = await GetAllDocsAsync<Holon>(CollHolons);
                var rows = docs.FindAll(h => !h.IsDeleted);
                result.Result = rows;
                result.IsLoaded = true;
                result.LoadedCount = rows.Count;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: LoadAllHolonsAsync failed: {ex.Message}");
            }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadAllHolonsAsync(holonType, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).GetAwaiter().GetResult();

        public override Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonGraphAsync(holon, saveChildren, recursive, maxChildDepth, 0);

        private async Task<OASISResult<IHolon>> SaveHolonGraphAsync(IHolon holon, bool saveChildren, bool recursive, int maxChildDepth, int currentChildDepth)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                if (IsVersionControlEnabled) throw new NotSupportedException("Zilliz historical Holon writes are not implemented.");
                var plan = HolonGraphWritePlan.CreateForSave(new[] { holon }, saveChildren, recursive, maxChildDepth, currentChildDepth);
                var rows = plan.Nodes.Select(node =>
                {
                    var snapshot = node.Snapshot;
                    var keys = snapshot.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
                    keys[Core.Enums.ProviderType.ZillizOASIS] = snapshot.Id.ToString("D");
                    var payload = JsonNode.Parse(node.CapturedIntentJson)!.AsObject();
                    payload.Remove("$type");
                    payload["Id"] = snapshot.Id;
                    payload["ParentHolonId"] = snapshot.ParentHolonId;
                    payload["ProviderUniqueStorageKey"] = JsonSerializer.SerializeToNode(keys);
                    return ToRow(payload, snapshot.Id.ToString("D"));
                }).ToArray();
                await UpsertRowsAsync(CollHolons, rows);

                foreach (var node in plan.Nodes)
                {
                    node.Source.Id = node.Snapshot.Id;
                    node.Source.ParentHolonId = node.Snapshot.ParentHolonId;
                    node.Source.ProviderUniqueStorageKey = node.Snapshot.ProviderUniqueStorageKey;
                }
                result.Result = holon;
                result.IsSaved = true;
                result.SavedCount = rows.Length;
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: {error.Message}", error);
            }
            return result;
        }

        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var saved = new List<IHolon>();
            var errors = new List<string>();
            foreach (var holon in holons)
            {
                var write = await SaveHolonGraphAsync(holon, saveChildren, recursive, maxChildDepth, curentChildDepth);
                if (write.IsError) { errors.Add(write.Message); if (!continueOnError) break; }
                else if (write.IsSaved && write.Result != null) { saved.Add(write.Result); result.SavedCount += write.SavedCount; }
            }
            result.Result = saved; result.IsError = errors.Count > 0; result.ErrorCount = errors.Count;
            result.IsSaved = result.SavedCount > 0; result.Message = string.Join("; ",errors);
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).GetAwaiter().GetResult();

        public async Task<OASISResult<bool>> DeleteHolonSoftAsync(Guid id, bool softDelete = true)
        {
            var deleted = await DeleteHolonRecordAsync(id, softDelete);
            return new OASISResult<bool>
            {
                Result = deleted.IsDeleted,
                IsDeleted = deleted.IsDeleted,
                DeletedCount = deleted.DeletedCount,
                IsError = deleted.IsError,
                ErrorCode = deleted.ErrorCode,
                Exception = deleted.Exception,
                Message = deleted.Message
            };
        }

        private async Task<OASISResult<IHolon>> DeleteHolonRecordAsync(Guid id, bool softDelete)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var key = id.ToString("D");
                var holon = await GetDocAsync<Holon>(CollHolons, key);
                if (holon == null || (softDelete && holon.IsDeleted))
                {
                    result.IsError = true;
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                    result.Message = $"ZillizOASIS: No holon to delete for ID '{id}'.";
                    return result;
                }
                if (softDelete)
                {
                    holon.DeletedDate = DateTime.UtcNow; NextGenSoftware.OASIS.API.Core.Holons.OChain.OChainStamper.StampDeletion(holon);
                    await UpsertDocAsync(CollHolons, key, holon);
                }
                else
                    await DeleteDocAsync(CollHolons, key);
                result.Result = holon;
                result.IsDeleted = true;
                result.DeletedCount = 1;
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: {error.Message}", error);
            }
            return result;
        }

        public OASISResult<bool> DeleteHolonSoft(Guid id, bool softDelete = true)
            => DeleteHolonSoftAsync(id, softDelete).GetAwaiter().GetResult();

        // ─── Search ─────────────────────────────────────────────────────────────



        // ─── Backend helpers ─────────────────────────────────────────────────────

        private StringContent Json(object o)
            => new StringContent(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json");

        private static Dictionary<string, object> ToRow<T>(T obj, string id)
        {
            var json = obj is IAvatarDetail detail
                ? StoredRecordJson.Serialize(detail)
                : JsonSerializer.Serialize(obj, obj!.GetType());
            if (Encoding.UTF8.GetByteCount(json) > 65535)
                throw new System.IO.InvalidDataException("Canonical Zilliz document exceeds its 65,535-byte VarChar schema.");
            var row = new Dictionary<string, object>
            {
                { "id", id },
                { "doc", json },
                { "username", "" },
                { "email", "" },
                { "parent_holon_id", "" },
                { "vector", new[] { 0.0f, 0.0f } }
            };
            using var d = JsonDocument.Parse(json);
            if (d.RootElement.TryGetProperty("Username", out var u) && u.ValueKind == JsonValueKind.String) row["username"] = u.GetString() ?? "";
            if (d.RootElement.TryGetProperty("Email", out var e) && e.ValueKind == JsonValueKind.String) row["email"] = e.GetString() ?? "";
            if (d.RootElement.TryGetProperty("ParentHolonId", out var p) && p.ValueKind == JsonValueKind.String) row["parent_holon_id"] = p.GetString() ?? "";
            return row;
        }

        private static string FieldColumn(string field) => field switch
        {
            "Username" => "username",
            "Email" => "email",
            "ParentHolonId" => "parent_holon_id",
            _ => field.ToLowerInvariant()
        };

        private static List<T> ParseData<T>(JsonElement root) where T : class
        {
            var list = new List<T>();
            if (root.GetProperty("code").GetInt32() != 0)
                throw new System.IO.InvalidDataException("Zilliz rejected the native read.");
            var data = root.GetProperty("data");
            foreach (var el in data.EnumerateArray())
            {
                if (!el.TryGetProperty("doc", out var docEl)) continue;
                var raw = docEl.GetString();
                if (string.IsNullOrEmpty(raw)) continue;
                var item = typeof(T) == typeof(AvatarDetail)
                    ? StoredRecordJson.DeserializeStored<T>(raw)
                    : JsonSerializer.Deserialize<T>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (item != null) list.Add(item);
            }
            return list;
        }

        private async Task<T?> GetDocAsync<T>(string collection, string id) where T : class
        {
            using var resp = await _http.PostAsync($"{_baseUrl}/v2/vectordb/entities/get",
                Json(new { collectionName = collection, id = new[] { id }, outputFields = new[] { "doc" }, consistencyLevel = "Strong" }));
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var list = ParseData<T>(doc.RootElement);
            return list.Count > 0 ? list[0] : null;
        }

        private async Task DeleteDocAsync(string collection, string id)
        {
            using var resp = await _http.PostAsync($"{_baseUrl}/v2/vectordb/entities/delete",
                Json(new { collectionName = collection, filter = $"id == \"{id}\"" }));
            resp.EnsureSuccessStatusCode();
            using var response = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            if (response.RootElement.GetProperty("code").GetInt32() != 0)
                throw new System.IO.InvalidDataException("Zilliz rejected the native deletion.");
        }

        private async Task<List<T>> QueryAsync<T>(string collection, string filter, int limit) where T : class
        {
            using var resp = await _http.PostAsync($"{_baseUrl}/v2/vectordb/entities/query",
                Json(new { collectionName = collection, filter, outputFields = new[] { "doc" }, consistencyLevel = "Strong", limit }));
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            return ParseData<T>(doc.RootElement);
        }

        private async Task<T?> FindOneAsync<T>(string collection, string field, string value) where T : class
        {
            var results = await QueryAsync<T>(collection, $"{FieldColumn(field)} == {JsonSerializer.Serialize(value)}", 1);
            return results.Count > 0 ? results[0] : null;
        }

        private async Task<List<T>> FindAllAsync<T>(string collection, string field, string value) where T : class
            => await QueryAsync<T>(collection, $"{FieldColumn(field)} == {JsonSerializer.Serialize(value)}", 1000);

        private async Task<List<T>> GetAllDocsAsync<T>(string collection) where T : class
            => await QueryAsync<T>(collection, "id != \"\"", 1000);

        // ─── Remaining IOASISStorageProvider surface ─────────────────────────────

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0)
            => LoadAvatarByProviderKeyAsync(providerKey, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            if (Guid.TryParse(providerKey, out var id))
                return await LoadAvatarAsync(id, version);

            var all = await LoadAllAvatarsAsync(version);
            if (all.IsError || all.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, all.Message);
                return result;
            }

            foreach (var avatar in all.Result)
            {
                if (avatar.ProviderUniqueStorageKey != null
                    && avatar.ProviderUniqueStorageKey.TryGetValue(ProviderType.Value, out var key)
                    && key == providerKey)
                {
                    result.Result = avatar;
                    return result;
                }
            }

            OASISErrorHandling.HandleError(ref result, $"Avatar with provider key '{providerKey}' not found.");
            return result;
        }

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

        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IHolon>();
            if (Guid.TryParse(providerKey, out var id))
                return await LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version);

            var all = await LoadAllHolonsAsync();
            if (all.IsError || all.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, all.Message);
                return result;
            }

            foreach (var holon in all.Result)
            {
                if (holon.ProviderUniqueStorageKey != null
                    && holon.ProviderUniqueStorageKey.TryGetValue(ProviderType.Value, out var key)
                    && key == providerKey)
                {
                    result.Result = holon;
                    return result;
                }
            }

            OASISErrorHandling.HandleError(ref result, $"Holon with provider key '{providerKey}' not found.");
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            if (Guid.TryParse(providerKey, out var id))
                return await LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);

            var parent = await LoadHolonAsync(providerKey);
            if (parent.IsError || parent.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, parent.Message);
                return result;
            }
            return await LoadHolonsForParentAsync(parent.Result.Id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
        }

        public override OASISResult<IHolon> DeleteHolon(Guid id)
            => DeleteHolonAsync(id).GetAwaiter().GetResult();

        public override Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id)
            => DeleteHolonRecordAsync(id, softDelete: true);

        public override OASISResult<IHolon> DeleteHolon(string providerKey)
            => DeleteHolonAsync(providerKey).GetAwaiter().GetResult();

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
            result.IsLoaded = true;
            result.LoadedCount = matches.Count;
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
                var rows = new List<IHolon>(all.Result);
                result.Result = rows;
                result.IsLoaded = true;
                result.LoadedCount = rows.Count;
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
            result.IsLoaded = true;
            result.LoadedCount = matches.Count;
            return result;
        }

        public override OASISResult<bool> Import(IEnumerable<IHolon> holons)
            => ImportAsync(holons).GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        {
            var result = new OASISResult<bool>();
            var saved = await SaveHolonsAsync(holons);
            result.Result = saved.IsSaved && !saved.IsError;
            result.IsError = saved.IsError;
            result.Exception = saved.Exception;
            result.Message = saved.Message;
            result.IsSaved = saved.IsSaved;
            result.SavedCount = saved.SavedCount;
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0)
            => ExportAllAsync(version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0)
            => await LoadAllHolonsAsync(HolonType.All, true, true, 0, 0, true, false, version);

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0)
            => ExportAllDataForAvatarByIdAsync(avatarId, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var all = await LoadAllHolonsAsync(HolonType.All, true, true, 0, 0, true, false, version);
            if (all.IsError || all.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, all.Message);
                return result;
            }

            var owned = new List<IHolon>();
            foreach (var holon in all.Result)
            {
                if (holon.CreatedByAvatarId == avatarId)
                    owned.Add(holon);
            }

            result.Result = owned;
            result.IsLoaded = true;
            result.LoadedCount = owned.Count;
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0)
            => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var avatar = await LoadAvatarByUsernameAsync(avatarUsername, version);
            if (avatar.IsError || avatar.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, avatar.Message);
                return result;
            }
            return await ExportAllDataForAvatarByIdAsync(avatar.Result.Id, version);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0)
            => ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).GetAwaiter().GetResult();

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var avatar = await LoadAvatarByEmailAsync(avatarEmailAddress, version);
            if (avatar.IsError || avatar.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, avatar.Message);
                return result;
            }
            return await ExportAllDataForAvatarByIdAsync(avatar.Result.Id, version);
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
                OASISErrorHandling.HandleError(ref result, $"ZillizOASIS: SearchAsync failed: {ex.Message}");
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

    }
}

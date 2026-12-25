using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json.Nodes;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS
{
    /// <summary>
    /// OASIS provider for PocketBase via its REST API.
    ///
    /// Requires PocketBase running (self-hosted single binary or PocketBase Cloud).
    /// Create three collections in the PocketBase Admin UI before use:
    ///   oasis_avatars      — fields: oasis_id (text, unique), username (text), email (text), is_deleted (bool), data_json (text)
    ///   oasis_avatar_details — fields: oasis_id (text, unique), username (text), email (text), data_json (text)
    ///   oasis_holons       — fields: oasis_id (text, unique), parent_holon_id (text), holon_type (number), is_deleted (bool), data_json (text)
    ///
    /// Constructor parameters:
    ///   baseUrl   — e.g. "https://myapp.pockethost.io" or "http://localhost:8090"
    ///   adminEmail, adminPassword — superuser credentials for the Admin API
    /// </summary>
    public partial class PocketBaseOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISDBStorageProvider
    {
        private readonly HttpClient _http;
        private readonly string _baseUrl;
        private readonly string _adminEmail;
        private readonly string _adminPassword;
        private string? _adminToken;

        private static readonly JsonSerializerOptions _jsonOpts = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public PocketBaseOASIS(string baseUrl, string adminEmail, string adminPassword)
            : this(baseUrl, adminEmail, adminPassword, new HttpClient()) { }

        public PocketBaseOASIS(string baseUrl, string adminEmail, string adminPassword, HttpClient httpClient)
        {
            _baseUrl = baseUrl.TrimEnd('/');
            _adminEmail = adminEmail;
            _adminPassword = adminPassword;
            _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            ProviderName = "PocketBaseOASIS";
            ProviderDescription = "PocketBase provider (self-hosted open-source backend REST API)";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.PocketBaseOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);
        }

        // ─── Auth ─────────────────────────────────────────────────────────────────

        private async Task EnsureAuthAsync()
        {
            if (_adminToken != null) return;
            var payload = new { identity = _adminEmail, password = _adminPassword };
            using var response = await _http.PostAsync($"{_baseUrl}/api/collections/_superusers/auth-with-password",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var token = doc.RootElement.GetProperty("token").GetString();
            if (string.IsNullOrWhiteSpace(token)) throw new JsonException("PocketBase authentication omitted its token.");
            _http.DefaultRequestHeaders.Remove("Authorization");
            _http.DefaultRequestHeaders.Add("Authorization", token);
            _adminToken = token;
        }

        // ─── Activation ───────────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            var result = new OASISResult<bool>();
            try
            {
                await EnsureAuthAsync();
                IsProviderActivated = true;
                result.Result = true; result.IsError = false;
                result.Message = "PocketBaseOASIS activated — authenticated with PocketBase admin API.";
            }
            catch (Exception ex) { IsProviderActivated = false; result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error activating provider — {ex.Message}"); }
            return result;
        }

        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().Result;
        public override Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            IsProviderActivated = false;
            _adminToken = null;
            _http.DefaultRequestHeaders.Remove("Authorization");
            return Task.FromResult(new OASISResult<bool> { Result = true, Message = "PocketBaseOASIS deactivated." });
        }
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().Result;

        // ─── Helpers ─────────────────────────────────────────────────────────────

        private static string Serialize(object obj) => JsonSerializer.Serialize(obj, _jsonOpts);
        private static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, _jsonOpts);

        private StringContent JsonContent(object obj) => new StringContent(Serialize(obj), Encoding.UTF8, "application/json");

        // PocketBase list response envelope
        private class PbList<T>
        {
            [JsonRequired, JsonPropertyName("items")] public List<T>? Items { get; set; }
            [JsonRequired, JsonPropertyName("page")] public int Page { get; set; }
            [JsonRequired, JsonPropertyName("perPage")] public int PerPage { get; set; }
            [JsonRequired, JsonPropertyName("totalItems")] public int TotalItems { get; set; }
            [JsonRequired, JsonPropertyName("totalPages")] public int TotalPages { get; set; }
        }
        private class PbRecord { [JsonPropertyName("oasis_id")] public string OasisId { get; set; } = ""; [JsonPropertyName("id")] public string Id { get; set; } = ""; [JsonPropertyName("data_json")] public string? DataJson { get; set; } [JsonPropertyName("is_deleted")] public bool IsDeleted { get; set; } }

        private async Task<PbRecord?> GetFirstAsync(string collection, string filter)
        {
            await EnsureAuthAsync();
            var url = $"{_baseUrl}/api/collections/{collection}/records?filter={Uri.EscapeDataString(filter)}&perPage=1&page=1&sort=id&skipTotal=false";
            using var response = await _http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            var page = ReadPage(await response.Content.ReadAsStringAsync(), 1);
            if (page.TotalItems > 1) throw new StorageIdentityAmbiguousException();
            return page.Items!.SingleOrDefault();
        }

        private async Task<List<PbRecord>> GetAllAsync(string collection, string? filter = null)
        {
            await EnsureAuthAsync();
            var all = new List<PbRecord>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int? total = null, perPage = null;
            for (var page = 1; ; page = checked(page + 1))
            {
                var url = $"{_baseUrl}/api/collections/{collection}/records?perPage=500&page={page}&sort=id&skipTotal=false{(filter != null ? $"&filter={Uri.EscapeDataString(filter)}" : "")}";
                using var response = await _http.GetAsync(url);
                response.EnsureSuccessStatusCode();
                var list = ReadPage(await response.Content.ReadAsStringAsync(), page);
                if (total.HasValue && (total.Value != list.TotalItems || perPage != list.PerPage))
                    throw new JsonException("PocketBase pagination metadata changed during collection read.");
                total = list.TotalItems; perPage = list.PerPage;
                foreach (var record in list.Items!)
                {
                    if (record == null || string.IsNullOrWhiteSpace(record.Id) || !ids.Add(record.Id))
                        throw new JsonException("PocketBase collection repeated or omitted a native record identity.");
                    all.Add(record);
                }
                if (page >= list.TotalPages) return all;
            }
        }

        private static PbList<PbRecord> ReadPage(string json, int page)
        {
            var list = Deserialize<PbList<PbRecord>>(json);
            if (list?.Items == null || list.Page != page || list.PerPage < 1 || list.TotalItems < 0
                || list.TotalPages != ((long)list.TotalItems + list.PerPage - 1) / list.PerPage
                || list.Items.Count != Math.Min(list.PerPage, Math.Max(0L, list.TotalItems - (long)(page - 1) * list.PerPage)))
                throw new JsonException("PocketBase list response omitted a complete, consistent page.");
            return list;
        }

        private async Task UpsertAsync(string collection, string oasisId, object row)
        {
            await EnsureAuthAsync();
            var existing = await GetFirstAsync(collection, $"oasis_id='{oasisId}'");
            if (existing != null && existing.OasisId != oasisId)
                throw new InvalidDataException("PocketBase lookup returned another logical identity.");
            var expected = JsonSerializer.SerializeToElement(row, _jsonOpts);
            try
            {
                using var response = existing != null
                    ? await _http.PatchAsync($"{_baseUrl}/api/collections/{collection}/records/{existing.Id}", JsonContent(row))
                    : await _http.PostAsync($"{_baseUrl}/api/collections/{collection}/records", JsonContent(row));
                response.EnsureSuccessStatusCode();
                var acknowledged = Deserialize<PbRecord>(await response.Content.ReadAsStringAsync());
                if (acknowledged == null || string.IsNullOrWhiteSpace(acknowledged.Id)
                    || acknowledged.OasisId != oasisId || existing != null && acknowledged.Id != existing.Id
                    || acknowledged.DataJson != expected.GetProperty("data_json").GetString()
                    || expected.TryGetProperty("is_deleted", out var deleted) && acknowledged.IsDeleted != deleted.GetBoolean())
                    throw new InvalidDataException("PocketBase omitted the exact canonical write acknowledgement.");
            }
            catch (Exception cause)
            {
                // A response/transport failure after dispatch does not prove absence
                // of a committed write. Preserve the proposed identity for reconciliation.
                throw new PocketBaseMutationReconciliationException(oasisId, existing == null ? "POST" : "PATCH", cause);
            }
        }

        // ─── Avatar saving ────────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                ArgumentNullException.ThrowIfNull(avatar);
                var id = avatar.Id == Guid.Empty ? Guid.NewGuid() : avatar.Id;
                var canonical = JsonSerializer.SerializeToNode(avatar, avatar.GetType(), _jsonOpts)!.AsObject();
                canonical["id"] = id.ToString("D");
                var keys = canonical["providerUniqueStorageKey"]?.AsObject() ?? new JsonObject();
                keys["PocketBaseOASIS"] = id.ToString("D");
                canonical["providerUniqueStorageKey"] = keys;
                var row = new { oasis_id = id.ToString("D"), username = avatar.Username ?? "", email = avatar.Email ?? "",
                    is_deleted = avatar.IsDeleted, data_json = canonical.ToJsonString(_jsonOpts) };
                await UpsertAsync("oasis_avatars", row.oasis_id, row);

                avatar.Id = id;
                avatar.ProviderUniqueStorageKey ??= new Dictionary<Core.Enums.ProviderType, string>();
                avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.PocketBaseOASIS] = row.oasis_id;
                result.Result = avatar; result.IsSaved = true; result.SavedCount = 1; result.Message = $"PocketBaseOASIS: Avatar '{avatar.Username}' saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error saving avatar: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;

        // ─── Avatar loading ───────────────────────────────────────────────────────

        private Avatar? ParseAvatar(PbRecord? rec) => rec == null || rec.IsDeleted ? null : (rec.DataJson != null ? Deserialize<Avatar>(rec.DataJson) : null);

        // A row flagged deleted before the record itself carried the mark still comes back marked.
        private static T MarkDeleted<T>(T record) where T : NextGenSoftware.OASIS.API.Core.Holons.HolonBase
        {
            if (record == null) return null;
            if (record.DeletedDate == DateTime.MinValue) record.DeletedDate = DateTime.UnixEpoch;
            record.IsActive = false;
            return record;
        }

        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var rec = await GetFirstAsync("oasis_avatars", $"oasis_id='{id}'");
                var avatar = rec != null && rec.IsDeleted && rec.DataJson != null ? MarkDeleted(Deserialize<Avatar>(rec.DataJson)) : ParseAvatar(rec);
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: No avatar found for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"PocketBaseOASIS: Avatar loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading avatar '{id}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var rec = await GetFirstAsync("oasis_avatars", $"username={Newtonsoft.Json.JsonConvert.ToString(username)}&&is_deleted=false");
                var avatar = ParseAvatar(rec);
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: No avatar found for username '{username}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"PocketBaseOASIS: Avatar loaded for username '{username}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading avatar by username '{username}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByUsername(string username, int version = 0) => LoadAvatarByUsernameAsync(username, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var rec = await GetFirstAsync("oasis_avatars", $"email={Newtonsoft.Json.JsonConvert.ToString(avatarEmail)}&&is_deleted=false");
                var avatar = ParseAvatar(rec);
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: No avatar found for email '{avatarEmail}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"PocketBaseOASIS: Avatar loaded for email '{avatarEmail}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading avatar by email '{avatarEmail}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadAvatarAsync(id, version);
            var result = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: providerKey '{providerKey}' is not a valid GUID."); return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => LoadAvatarByProviderKeyAsync(providerKey, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            try
            {
                var recs = await GetAllAsync("oasis_avatars", "is_deleted=false");
                var avatars = recs.Select(r => r.DataJson != null ? Deserialize<Avatar>(r.DataJson) : null).Where(a => a != null).Cast<IAvatar>().ToList();
                result.Result = avatars; result.IsLoaded = true; result.LoadedCount = avatars.Count; result.Message = $"PocketBaseOASIS: Loaded {avatars.Count} avatar(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading all avatars: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;

        // ─── Avatar deletion ──────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                await EnsureAuthAsync();
                var rec = await GetFirstAsync("oasis_avatars", $"oasis_id='{id}'");
                if (rec == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Avatar '{id}' not found."); return result; }
                if (rec.OasisId != id.ToString("D"))
                    throw new InvalidDataException("PocketBase lookup returned another logical identity.");

                var path = $"{_baseUrl}/api/collections/oasis_avatars/records/{rec.Id}";
                var detail = softDelete ? null : await GetFirstAsync("oasis_avatar_details", $"oasis_id='{id}'");
                if (detail != null)
                {
                    if (detail.OasisId != rec.OasisId)
                        throw new InvalidDataException("PocketBase returned an avatar detail for another identity.");
                    using var batch = await _http.PostAsync($"{_baseUrl}/api/batch", JsonContent(new
                    {
                        requests = new[]
                        {
                            new { method = "DELETE", url = $"/api/collections/oasis_avatars/records/{Uri.EscapeDataString(rec.Id)}" },
                            new { method = "DELETE", url = $"/api/collections/oasis_avatar_details/records/{Uri.EscapeDataString(detail.Id)}" }
                        }
                    }));
                    batch.EnsureSuccessStatusCode();
                    using var receipt = JsonDocument.Parse(await batch.Content.ReadAsStringAsync());
                    if (receipt.RootElement.ValueKind != JsonValueKind.Array || receipt.RootElement.GetArrayLength() != 2 ||
                        receipt.RootElement.EnumerateArray().Any(item => !item.TryGetProperty("status", out var status) ||
                            !status.TryGetInt32(out var code) || code != 204))
                        throw new InvalidDataException("PocketBase did not acknowledge both record deletes.");
                    return new OASISResult<bool> { Result = true, IsDeleted = true, DeletedCount = 1 };
                }
                using var response = softDelete
                    ? await _http.PatchAsync(path, JsonContent(DeletedBody<Avatar>(rec)))
                    : await _http.DeleteAsync(path);
                response.EnsureSuccessStatusCode();
                if (softDelete)
                {
                    var deleted = Deserialize<PbRecord>(await response.Content.ReadAsStringAsync());
                    if (deleted == null || deleted.Id != rec.Id || deleted.OasisId != rec.OasisId || !deleted.IsDeleted)
                        throw new InvalidDataException("PocketBase did not acknowledge the requested avatar soft deletion.");
                }
                else if (response.StatusCode != System.Net.HttpStatusCode.NoContent)
                    throw new InvalidDataException("PocketBase did not acknowledge the requested avatar hard deletion.");

                result.Result = true;
                result.IsDeleted = true;
                result.DeletedCount = 1;
                result.Message = $"PocketBaseOASIS: Avatar '{id}' {(softDelete ? "soft" : "hard")}-deleted.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error deleting avatar '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;

        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string username, bool softDelete = true)
        {
            var a = await LoadAvatarByUsernameAsync(username);
            if (a.IsError || a.Result == null) return new OASISResult<bool> { IsError = true, ErrorCode = a.ErrorCode, ErrorCount = a.ErrorCount, Exception = a.Exception, Message = a.Message };
            return await DeleteAvatarAsync(a.Result.Id, softDelete);
        }

        public override OASISResult<bool> DeleteAvatarByUsername(string username, bool softDelete = true) => DeleteAvatarByUsernameAsync(username, softDelete).Result;

        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string email, bool softDelete = true)
        {
            var a = await LoadAvatarByEmailAsync(email);
            if (a.IsError || a.Result == null) return new OASISResult<bool> { IsError = true, ErrorCode = a.ErrorCode, ErrorCount = a.ErrorCount, Exception = a.Exception, Message = a.Message };
            return await DeleteAvatarAsync(a.Result.Id, softDelete);
        }

        public override OASISResult<bool> DeleteAvatarByEmail(string email, bool softDelete = true) => DeleteAvatarByEmailAsync(email, softDelete).Result;

        public override Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true)
            => GuidProviderKeyDeletion.DeleteAvatarAsync(providerKey, softDelete, DeleteAvatarAsync);

        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) => DeleteAvatarAsync(providerKey, softDelete).Result;

        // ─── AvatarDetail ─────────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatarDetail)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var id = avatarDetail.Id == Guid.Empty ? Guid.NewGuid() : avatarDetail.Id;
                var payload = StoredRecordJson.Project<AvatarDetail>(avatarDetail);
                payload.Id = id;
                var row = new { oasis_id = id.ToString("D"), username = avatarDetail.Username ?? "", email = avatarDetail.Email ?? "", data_json = StoredRecordJson.Serialize(payload) };
                await UpsertAsync("oasis_avatar_details", row.oasis_id, row);
                avatarDetail.Id = id;
                result.Result = avatarDetail; result.IsSaved = true; result.SavedCount = 1; result.Message = "PocketBaseOASIS: AvatarDetail saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error saving avatar detail: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail) => SaveAvatarDetailAsync(avatarDetail).Result;

        private static AvatarDetail ParseAvatarDetail(PbRecord record)
        {
            var detail = StoredRecordJson.Deserialize<AvatarDetail>(record.DataJson);
            if (detail == null || !Guid.TryParse(record.OasisId, out var id) || detail.Id != id)
                throw new InvalidDataException("PocketBase returned an invalid avatar detail payload or record identity.");

            return detail;
        }

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var rec = await GetFirstAsync("oasis_avatar_details", $"oasis_id='{id}'");
                if (rec == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: No avatar detail found for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = ParseAvatarDetail(rec); result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"PocketBaseOASIS: AvatarDetail loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading avatar detail '{id}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var rec = await GetFirstAsync("oasis_avatar_details", $"username={Newtonsoft.Json.JsonConvert.ToString(username)}");
                if (rec == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: No avatar detail found for username '{username}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = ParseAvatarDetail(rec); result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"PocketBaseOASIS: AvatarDetail loaded for username '{username}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading avatar detail by username '{username}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string username, int version = 0) => LoadAvatarDetailByUsernameAsync(username, version).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string email, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var rec = await GetFirstAsync("oasis_avatar_details", $"email={Newtonsoft.Json.JsonConvert.ToString(email)}");
                if (rec == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: No avatar detail found for email '{email}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = ParseAvatarDetail(rec); result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"PocketBaseOASIS: AvatarDetail loaded for email '{email}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading avatar detail by email '{email}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string email, int version = 0) => LoadAvatarDetailByEmailAsync(email, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatarDetail>>();
            try
            {
                var recs = await GetAllAsync("oasis_avatar_details");
                var details = recs.Select(ParseAvatarDetail).Cast<IAvatarDetail>().ToList();
                result.Result = details; result.IsLoaded = true; result.LoadedCount = details.Count; result.Message = $"PocketBaseOASIS: Loaded {details.Count} avatar detail(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading all avatar details: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;

        // ─── Holon saving ─────────────────────────────────────────────────────────

        public override Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonGraphAsync(holon, saveChildren, recursive, maxChildDepth, 0);

        private async Task<OASISResult<IHolon>> SaveHolonGraphAsync(IHolon holon, bool saveChildren, bool recursive, int maxChildDepth, int currentDepth)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var plan = HolonGraphWritePlan.CreateForSave(new[] { holon }, saveChildren, recursive, maxChildDepth, currentDepth);
                foreach (var node in plan.Nodes)
                {
                    var snapshot = node.Snapshot;
                    var id = snapshot.Id.ToString("D");
                    snapshot.ProviderUniqueStorageKey ??= new Dictionary<Core.Enums.ProviderType, string>();
                    snapshot.ProviderUniqueStorageKey[Core.Enums.ProviderType.PocketBaseOASIS] = id;
                    var row = new
                    {
                        oasis_id = id,
                        parent_holon_id = snapshot.ParentHolonId == Guid.Empty ? "" : snapshot.ParentHolonId.ToString("D"),
                        holon_type = (int)snapshot.HolonType,
                        is_deleted = snapshot.IsDeleted,
                        data_json = Serialize(snapshot)
                    };
                    await UpsertAsync("oasis_holons", id, row).ConfigureAwait(false);
                    node.Source.Id = snapshot.Id;
                    node.Source.ParentHolonId = snapshot.ParentHolonId;
                    node.Source.ProviderUniqueStorageKey = snapshot.ProviderUniqueStorageKey;
                    result.Result = holon;
                    result.IsSaved = true;
                    result.SavedCount++;
                }
                result.Message = $"PocketBaseOASIS: {result.SavedCount} holon(s) saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error saving holon '{holon?.Name}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var saved = new List<IHolon>();
            var errors = new List<string>();
            foreach (var holon in holons)
            {
                var write = await SaveHolonGraphAsync(holon, saveChildren, recursive, maxChildDepth, curentChildDepth).ConfigureAwait(false);
                if (write.IsSaved && write.Result != null)
                {
                    saved.Add(write.Result);
                    result.SavedCount += write.SavedCount;
                }
                if (write.IsError)
                {
                    errors.Add(write.Message);
                    result.Exception ??= write.Exception;
                    if (!continueOnError) break;
                }
            }

            result.Result = saved;
            result.IsSaved = saved.Count > 0;
            result.IsError = errors.Count > 0;
            result.ErrorCount = errors.Count;
            result.Message = result.IsError ? string.Join("; ", errors) : $"PocketBaseOASIS: {result.SavedCount} holon(s) saved.";
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;

        // ─── Holon loading ────────────────────────────────────────────────────────

        // The delete writes the mark on the record together with the native flag.
        private Dictionary<string, object> DeletedBody<T>(PbRecord rec) where T : NextGenSoftware.OASIS.API.Core.Holons.HolonBase
        {
            var body = new Dictionary<string, object> { ["is_deleted"] = true };
            var record = rec.DataJson == null ? null : Deserialize<T>(rec.DataJson);
            if (record == null) return body;
            record.DeletedDate = DateTime.UtcNow;
            record.IsActive = false;
            body["data_json"] = Serialize(record);
            return body;
        }

        private Holon? ParseHolon(PbRecord? rec)
        {
            if (rec == null || rec.IsDeleted) return null;
            if (string.IsNullOrWhiteSpace(rec.DataJson)) throw new InvalidDataException("PocketBase omitted its canonical holon payload.");
            var holon = Deserialize<Holon>(rec.DataJson);
            if (holon == null || holon.Id == Guid.Empty || rec.OasisId != holon.Id.ToString("D") || holon.IsDeleted)
                throw new InvalidDataException("PocketBase native identity/deletion projection differs from its canonical holon.");
            return holon;
        }

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var rec = await GetFirstAsync("oasis_holons", $"oasis_id='{id}'");
                var holon = rec != null && rec.IsDeleted && rec.DataJson != null ? MarkDeleted(Deserialize<Holon>(rec.DataJson)) : ParseHolon(rec);
                if (holon == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: No holon found for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = holon; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"PocketBaseOASIS: Holon loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading holon '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version);
            var result = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: providerKey '{providerKey}' is not a valid GUID."); return result;
        }

        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                string? filter = type == HolonType.All ? "is_deleted=false" : $"is_deleted=false&&holon_type={((int)type)}";
                var recs = await GetAllAsync("oasis_holons", filter);
                var holons = recs.Select(ParseHolon).Where(h => h != null).Cast<IHolon>().ToList();
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"PocketBaseOASIS: Loaded {holons.Count} holon(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading all holons: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                string filter = type == HolonType.All ? $"parent_holon_id='{id}'&&is_deleted=false" : $"parent_holon_id='{id}'&&is_deleted=false&&holon_type={(int)type}";
                var recs = await GetAllAsync("oasis_holons", filter);
                var holons = recs.Select(ParseHolon).Where(h => h != null).Cast<IHolon>().ToList();
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"PocketBaseOASIS: Loaded {holons.Count} holon(s) for parent '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: Error loading holons for parent '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
            var result = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: providerKey '{providerKey}' is not a valid GUID."); return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        // ─── Holon deletion ───────────────────────────────────────────────────────

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                await EnsureAuthAsync();
                var rec = await GetFirstAsync("oasis_holons", $"oasis_id='{id}' && is_deleted=false");
                if (rec == null) { OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: No holon found with ID '{id}'."); return result; }
                var loaded = ParseHolon(rec);
                using var response = await _http.PatchAsync(
                    $"{_baseUrl}/api/collections/oasis_holons/records/{rec.Id}",
                    JsonContent(DeletedBody<Holon>(rec)));
                response.EnsureSuccessStatusCode();
                var deleted = Deserialize<PbRecord>(await response.Content.ReadAsStringAsync());
                if (deleted == null || deleted.Id != rec.Id || deleted.OasisId != rec.OasisId || !deleted.IsDeleted)
                    throw new InvalidDataException("PocketBase did not acknowledge the requested holon deletion.");

                loaded.DeletedDate = DateTime.UtcNow;
                result.Result = loaded;
                result.IsDeleted = true;
                result.DeletedCount = 1;
                result.Message = $"PocketBaseOASIS: Holon '{id}' soft-deleted.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<IHolon> DeleteHolon(Guid id) => DeleteHolonAsync(id).Result;

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await DeleteHolonAsync(id);
            var result = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref result, $"PocketBaseOASIS: providerKey '{providerKey}' is not a valid GUID."); return result;
        }

        public override OASISResult<IHolon> DeleteHolon(string providerKey) => DeleteHolonAsync(providerKey).Result;

        // ─── Search ───────────────────────────────────────────────────────────────

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        {
            var result = new OASISResult<ISearchResults>();
            try
            {
                string? query = searchParams.SearchGroups?.OfType<SearchTextGroup>().FirstOrDefault()?.SearchQuery?.ToLower();
                var all = await LoadAllHolonsAsync(loadChildren: loadChildren, recursive: recursive,
                    maxChildDepth: maxChildDepth, continueOnError: continueOnError, version: version);
                if (all.IsError)
                    return new OASISResult<ISearchResults>
                    {
                        IsError = true,
                        ErrorCode = all.ErrorCode,
                        ErrorCount = all.ErrorCount,
                        Exception = all.Exception,
                        Message = all.Message
                    };
                var holons = all.Result?.ToList() ?? new List<IHolon>();
                if (!string.IsNullOrEmpty(query)) holons = holons.Where(h => h.Name?.ToLower().Contains(query) == true || h.Description?.ToLower().Contains(query) == true).ToList();
                result.Result = new SearchResults { SearchResultHolons = holons, NumberOfResults = holons.Count };
                result.IsError = false; result.Message = $"PocketBaseOASIS: Found {holons.Count} holon(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
            => SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;

        // ─── Metadata ─────────────────────────────────────────────────────────────

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var all = await LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
            if (all.IsError) return all;
            var holons = all.Result?.Where(h => h.MetaData != null && h.MetaData.TryGetValue(metaKey, out var v) && v?.ToString() == metaValue).ToList() ?? new List<IHolon>();
            return new OASISResult<IEnumerable<IHolon>> { Result = holons, IsLoaded = true, LoadedCount = holons.Count, Message = $"PocketBaseOASIS: Loaded {holons.Count} holon(s) where {metaKey}={metaValue}." };
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var all = await LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
            if (all.IsError) return all;
            bool IsMatch(IHolon h) { if (h.MetaData == null) return false; var checks = metaKeyValuePairs.Select(kvp => h.MetaData.TryGetValue(kvp.Key, out var v) && v?.ToString() == kvp.Value); return metaKeyValuePairMatchMode == MetaKeyValuePairMatchMode.Any ? checks.Any(c => c) : checks.All(c => c); }
            var holons = all.Result?.Where(IsMatch).ToList() ?? new List<IHolon>();
            return new OASISResult<IEnumerable<IHolon>> { Result = holons, IsLoaded = true, LoadedCount = holons.Count, Message = $"PocketBaseOASIS: Loaded {holons.Count} holon(s) matching metadata filter." };
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        // ─── Import / Export ──────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons) { var s = await SaveHolonsAsync(holons); return new OASISResult<bool> { Result = !s.IsError, IsError = s.IsError, IsSaved = s.IsSaved, SavedCount = s.SavedCount, ErrorCount = s.ErrorCount, Exception = s.Exception, Message = s.Message }; }
        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => ImportAsync(holons).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0) => await LoadAllHolonsAsync(version: version);
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0) => ExportAllAsync(version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
        {
            var all = await LoadAllHolonsAsync(version: version);
            if (all.IsError) return all;
            var holons = all.Result?.Where(h => h.CreatedByAvatarId == avatarId).ToList() ?? new List<IHolon>();
            return new OASISResult<IEnumerable<IHolon>> { Result = holons, IsLoaded = true, LoadedCount = holons.Count, Message = $"PocketBaseOASIS: Exported {holons.Count} holon(s) for avatar '{avatarId}'." };
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => ExportAllDataForAvatarByIdAsync(avatarId, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0) { var a = await LoadAvatarByUsernameAsync(avatarUsername); if (a.IsError || a.Result == null) return new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = a.ErrorCode, Exception = a.Exception, Message = a.Message }; return await ExportAllDataForAvatarByIdAsync(a.Result.Id, version); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0) => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0) { var a = await LoadAvatarByEmailAsync(avatarEmailAddress); if (a.IsError || a.Result == null) return new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = a.ErrorCode, Exception = a.Exception, Message = a.Message }; return await ExportAllDataForAvatarByIdAsync(a.Result.Id, version); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0) => ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).Result;

        public bool IsVersionControlEnabled { get; set; } = false;
    }
}

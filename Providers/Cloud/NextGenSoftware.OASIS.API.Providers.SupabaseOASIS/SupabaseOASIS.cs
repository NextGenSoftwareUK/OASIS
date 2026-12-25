using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS
{
    /// <summary>
    /// OASIS provider for Supabase (PostgreSQL via PostgREST REST API).
    ///
    /// Uses Supabase's auto-generated REST API — no Supabase SDK required.
    /// Create the three required tables in Supabase SQL editor before use:
    ///
    ///   CREATE TABLE oasis_avatars (
    ///       id UUID PRIMARY KEY, username TEXT, email TEXT,
    ///       is_deleted BOOLEAN DEFAULT FALSE, data_json TEXT
    ///   );
    ///   CREATE TABLE oasis_avatar_details (
    ///       id UUID PRIMARY KEY, username TEXT, email TEXT, data_json TEXT
    ///   );
    ///   CREATE TABLE oasis_holons (
    ///       id UUID PRIMARY KEY, parent_holon_id UUID, holon_type INT DEFAULT 0,
    ///       is_deleted BOOLEAN DEFAULT FALSE, data_json TEXT
    ///   );
    ///
    /// Optional, for CQL breadth (comparisons, string operators, NOT, metadata equality, ordering): apply the additive,
    /// idempotent Migrations/001_cql_breadth.sql once. It adds generated columns derived from data_json and never
    /// changes existing rows or columns; activation detects them, and without them the provider stays identity-only.
    ///
    /// Constructor parameters:
    ///   supabaseUrl  — e.g. "https://xyzxyz.supabase.co"
    ///   apiKey       — anon key or service_role key from Supabase → Settings → API
    /// </summary>
    public partial class SupabaseOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISDBStorageProvider
    {
        private readonly HttpClient _http;
        private readonly string _baseUrl;
        private readonly string _apiKey;
        private readonly AuthenticationHeaderValue? _legacyAuthorization;

        private static readonly JsonSerializerOptions _jsonOpts = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public SupabaseOASIS(string supabaseUrl, string apiKey)
            : this(supabaseUrl, apiKey, new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })) { }

        public SupabaseOASIS(string supabaseUrl, string apiKey, HttpClient httpClient, string restApiPath = "/rest/v1")
            : this(supabaseUrl, apiKey, httpClient, restApiPath, null) { }

        protected SupabaseOASIS(string supabaseUrl, string apiKey, HttpClient httpClient, string restApiPath, string? readerToken)
        {
            // Hosted Supabase uses /rest/v1; a directly hosted PostgREST service
            // explicitly selects an empty path. Never guess or retry another route.
            if (restApiPath == null || restApiPath.Length > 0 && (!restApiPath.StartsWith("/") || restApiPath.Contains("?") || restApiPath.Contains("#")))
                throw new ArgumentException("Supply a REST path or an explicit empty path.", nameof(restApiPath));
            if (!Uri.TryCreate(supabaseUrl, UriKind.Absolute, out var endpoint) ||
                (endpoint.Scheme != Uri.UriSchemeHttps && !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)) ||
                endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
                throw new ArgumentException("Use HTTPS or loopback HTTP without embedded credentials, query or fragment.", nameof(supabaseUrl));
            ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
            _baseUrl = endpoint.AbsoluteUri.TrimEnd('/') + restApiPath.TrimEnd('/');
            _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _apiKey = apiKey;
            if (readerToken != null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(readerToken);
                _legacyAuthorization = new AuthenticationHeaderValue("Bearer", readerToken);
            }
            else if (!apiKey.StartsWith("sb_secret_", StringComparison.Ordinal) &&
                !apiKey.StartsWith("sb_publishable_", StringComparison.Ordinal))
                _legacyAuthorization = new AuthenticationHeaderValue("Bearer", apiKey);
            ProviderName = "SupabaseOASIS";
            ProviderDescription = "Supabase provider (PostgREST REST API over PostgreSQL)";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.SupabaseOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);
        }

        // ─── Activation ───────────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            var result = new OASISResult<bool>();
            try
            {
                using var request = CreatePostgrestRequest(HttpMethod.Get, "oasis_holons?select=id&limit=0");
                using var response = await _http.SendAsync(request).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                using var rows = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                if (rows.RootElement.ValueKind != JsonValueKind.Array) throw new System.IO.InvalidDataException("Expected a PostgREST array.");
                _cqlBreadthAvailable = await ProbeCqlBreadthColumnsAsync().ConfigureAwait(false);
                IsProviderActivated = true;
                result.Result = true; result.IsError = false;
                result.Message = "SupabaseOASIS activated — connected to Supabase PostgREST.";
            }
            catch (Exception ex)
            {
                IsProviderActivated = false;
                result.Exception = ex;
                OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error activating provider — {ex.Message}");
            }
            return result;
        }

        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();

        public override Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            IsProviderActivated = false;
            return Task.FromResult(new OASISResult<bool> { Result = true, IsError = false, Message = "SupabaseOASIS deactivated." });
        }

        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().GetAwaiter().GetResult();

        // ─── Helpers ─────────────────────────────────────────────────────────────

        private HttpRequestMessage CreatePostgrestRequest(HttpMethod method, string path)
        {
            if (_legacyAuthorization == null && _http.DefaultRequestHeaders.Contains("Authorization"))
                throw new InvalidOperationException("Supabase API keys require an HTTP client without default Authorization.");

            var request = new HttpRequestMessage(method, $"{_baseUrl}/{path}");
            request.Headers.Add("apikey", _apiKey);
            request.Headers.Authorization = _legacyAuthorization;
            return request;
        }

        private static string Serialize(object obj) => JsonSerializer.Serialize(obj, _jsonOpts);
        private static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, _jsonOpts);
        private static List<T> DeserializeList<T>(string json) =>
            JsonSerializer.Deserialize<List<T>>(json, _jsonOpts)
            ?? throw new JsonException("Supabase must return a JSON array for a row collection.");

        private StringContent JsonContent(object obj) => new StringContent(Serialize(obj), Encoding.UTF8, "application/json");

        // ─── Row model ────────────────────────────────────────────────────────────

        private async Task UpsertAvatarRowAsync(string table, Guid id, object row, bool includeDeletion = false)
        {
            var columns = includeDeletion ? "id,username,email,is_deleted,data_json" : "id,username,email,data_json";
            var proposed = JsonSerializer.SerializeToNode(row, _jsonOpts);
            using var request = CreatePostgrestRequest(HttpMethod.Post, $"{table}?select={columns}");
            request.Content = JsonContent(row);
            request.Headers.Add("Prefer", "resolution=merge-duplicates,return=representation");
            try
            {
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                using var document = JsonDocument.Parse(await ReadBoundedBody(response, default).ConfigureAwait(false));
                var rows = document.RootElement;
                if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != 1
                    || !rows[0].GetProperty("id").TryGetGuid(out var acknowledgedId) || acknowledgedId != id
                    || !System.Text.Json.Nodes.JsonNode.DeepEquals(proposed, System.Text.Json.Nodes.JsonNode.Parse(rows[0].GetRawText())))
                    throw new System.IO.InvalidDataException("Supabase acknowledgement does not match the proposed avatar row.");
            }
            catch (Exception cause)
            {
                throw new SupabaseMutationReconciliationException(id, cause);
            }
        }

        private record AvatarRow(string id, string username, string email, bool is_deleted, string data_json);
        private record AvatarDetailRow(string id, string username, string email, string data_json);
        // PostgREST bulk upserts require the same keys on root and child rows.
        private record HolonRow(string id,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? parent_holon_id,
            int holon_type, bool is_deleted, string data_json);

        // ─── Avatar saving ────────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var id = avatar.Id == Guid.Empty ? Guid.NewGuid() : avatar.Id;
                var projection = JsonSerializer.SerializeToNode(avatar, avatar.GetType(), _jsonOpts)!.AsObject();
                projection["id"] = id;
                if (projection["providerUniqueStorageKey"] is not System.Text.Json.Nodes.JsonObject keys)
                {
                    keys = new System.Text.Json.Nodes.JsonObject();
                    projection["providerUniqueStorageKey"] = keys;
                }
                keys["SupabaseOASIS"] = id.ToString("D");
                var json = projection.ToJsonString(_jsonOpts);
                var row = new { id, username = avatar.Username ?? "", email = avatar.Email ?? "",
                    is_deleted = avatar.IsDeleted, data_json = json };
                await UpsertAvatarRowAsync("oasis_avatars", id, row, includeDeletion: true).ConfigureAwait(false);

                avatar.Id = id;
                avatar.ProviderUniqueStorageKey ??= new Dictionary<Core.Enums.ProviderType, string>();
                avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.SupabaseOASIS] = id.ToString("D");
                result.Result = avatar;
                result.IsSaved = true;
                result.SavedCount = 1;
                result.Message = $"SupabaseOASIS: Avatar '{avatar.Username}' saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error saving avatar '{avatar.Username}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;

        // ─── Avatar loading ───────────────────────────────────────────────────────

        private Avatar ParseAvatarRow(AvatarRow row)
        {
            var avatar = Deserialize<Avatar>(row.data_json);
            if (avatar == null || !Guid.TryParse(row.id, out var id) || avatar.Id != id)
                throw new System.IO.InvalidDataException("Supabase returned an invalid avatar payload or row identity.");
            return avatar;
        }

        private static AvatarDetail ParseAvatarDetailRow(AvatarDetailRow row)
        {
            var detail = StoredRecordJson.Deserialize<AvatarDetail>(row.data_json);
            if (detail == null || !Guid.TryParse(row.id, out var id) || detail.Id != id)
                throw new System.IO.InvalidDataException("Supabase returned an invalid avatar detail payload or row identity.");
            return detail;
        }

        private static OASISResult<T> AvatarLookupError<T>(OASISResult<IAvatar> lookup) => new()
        {
            IsError = true,
            ErrorCount = lookup.ErrorCount,
            ErrorCode = lookup.ErrorCode,
            Exception = lookup.Exception,
            Message = lookup.Message
        };

        private async Task<Avatar?> GetAvatarByFilterAsync(string filter, bool includeDeleted = false)
        {
            var rows = await ReadCompleteRows($"oasis_avatars?{filter}{(includeDeleted ? "" : "&is_deleted=eq.false")}",
                DeserializeList<AvatarRow>, row => ParseAvatarRow(row).Id, default, singleIdentity: true).ConfigureAwait(false);
            return rows.Count == 0 ? null : rows[0].is_deleted ? MarkDeleted(ParseAvatarRow(rows[0])) : ParseAvatarRow(rows[0]);
        }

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
                var avatar = await GetAvatarByFilterAsync($"id=eq.{id}", includeDeleted: true).ConfigureAwait(false);
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No avatar found with ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                if (avatar.Id != id)
                    throw new System.IO.InvalidDataException("Supabase returned a different avatar identity.");
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"SupabaseOASIS: Avatar loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading avatar by ID '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var avatar = await GetAvatarByFilterAsync($"username=eq.{Uri.EscapeDataString(username)}").ConfigureAwait(false);
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No avatar found with username '{username}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"SupabaseOASIS: Avatar loaded for username '{username}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading avatar by username '{username}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByUsername(string username, int version = 0) => LoadAvatarByUsernameAsync(username, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var avatar = await GetAvatarByFilterAsync($"email=eq.{Uri.EscapeDataString(avatarEmail)}").ConfigureAwait(false);
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No avatar found with email '{avatarEmail}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"SupabaseOASIS: Avatar loaded for email '{avatarEmail}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading avatar by email '{avatarEmail}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadAvatarAsync(id, version).ConfigureAwait(false);
            var result = new OASISResult<IAvatar>();
            OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: providerKey '{providerKey}' is not a valid GUID.");
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => LoadAvatarByProviderKeyAsync(providerKey, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            try
            {
                var rows = await ReadCompleteRows("oasis_avatars?is_deleted=eq.false", DeserializeList<AvatarRow>, row => ParseAvatarRow(row).Id, default).ConfigureAwait(false);
                var avatars = rows.Select(r => ParseAvatarRow(r)).Cast<IAvatar>().ToList();
                result.Result = avatars; result.IsLoaded = true; result.LoadedCount = avatars.Count; result.Message = $"SupabaseOASIS: Loaded {avatars.Count} avatar(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading all avatars: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;

        // ─── Avatar deletion ──────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                var activeFilter = softDelete ? "&is_deleted=eq.false" : "";
                using var request = CreatePostgrestRequest(softDelete ? HttpMethod.Patch : HttpMethod.Delete,
                    $"oasis_avatars?id=eq.{id}{activeFilter}&select=id,is_deleted");
                request.Headers.Add("Prefer", "return=representation");
                if (softDelete)
                    {
                    var live = await GetAvatarByFilterAsync($"id=eq.{id}").ConfigureAwait(false);
                    var body = new Dictionary<string, object> { ["is_deleted"] = true };
                    if (live != null)
                    {
                        live.DeletedDate = DateTime.UtcNow;
                        live.IsActive = false;
                        body["data_json"] = Serialize(live);
                    }
                    request.Content = JsonContent(body);
                }

                bool found;
                try
                {
                    using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                    response.EnsureSuccessStatusCode();
                    using var document = JsonDocument.Parse(await ReadBoundedBody(response, default).ConfigureAwait(false));
                    var rows = document.RootElement;
                    if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 1)
                        throw new System.IO.InvalidDataException("Supabase returned an invalid avatar deletion acknowledgement.");

                    found = rows.GetArrayLength() == 1;
                    if (found && (!rows[0].GetProperty("id").TryGetGuid(out var acknowledgedId) || acknowledgedId != id
                        || (softDelete && !rows[0].GetProperty("is_deleted").GetBoolean())))
                        throw new System.IO.InvalidDataException("Supabase did not acknowledge deletion of the requested avatar.");
                }
                catch (Exception cause) { throw new SupabaseMutationReconciliationException(id, cause); }

                if (!found)
                {
                    OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No avatar found with ID '{id}'.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                    return result;
                }

                result.Result = true;
                result.IsDeleted = true;
                result.DeletedCount = 1;
                result.Message = $"SupabaseOASIS: Avatar '{id}' {(softDelete ? "soft" : "hard")}-deleted.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error deleting avatar '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;

        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string username, bool softDelete = true)
        {
            var loaded = await LoadAvatarByUsernameAsync(username).ConfigureAwait(false);
            if (loaded.IsError) return AvatarLookupError<bool>(loaded);
            return await DeleteAvatarAsync(loaded.Result.Id, softDelete).ConfigureAwait(false);
        }

        public override OASISResult<bool> DeleteAvatarByUsername(string username, bool softDelete = true) => DeleteAvatarByUsernameAsync(username, softDelete).Result;

        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string email, bool softDelete = true)
        {
            var loaded = await LoadAvatarByEmailAsync(email).ConfigureAwait(false);
            if (loaded.IsError) return AvatarLookupError<bool>(loaded);
            return await DeleteAvatarAsync(loaded.Result.Id, softDelete).ConfigureAwait(false);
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
                var projection = StoredRecordJson.Project<AvatarDetail>(avatarDetail);
                projection.Id = id;
                var json = StoredRecordJson.Serialize(projection);
                var row = new { id, username = avatarDetail.Username ?? "", email = avatarDetail.Email ?? "", data_json = json };
                await UpsertAvatarRowAsync("oasis_avatar_details", id, row).ConfigureAwait(false);

                avatarDetail.Id = id;
                result.Result = avatarDetail;
                result.IsSaved = true;
                result.SavedCount = 1;
                result.Message = "SupabaseOASIS: AvatarDetail saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error saving avatar detail: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail) => SaveAvatarDetailAsync(avatarDetail).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var rows = await ReadCompleteRows($"oasis_avatar_details?id=eq.{id}",
                    DeserializeList<AvatarDetailRow>, row => ParseAvatarDetailRow(row).Id, default, singleIdentity: true).ConfigureAwait(false);
                if (rows.Count == 0) { OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No avatar detail found for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                if (rows[0].id != id.ToString("D"))
                    throw new System.IO.InvalidDataException("Supabase returned a different avatar detail identity.");
                result.Result = ParseAvatarDetailRow(rows[0]); result.IsLoaded = true; result.LoadedCount = 1;
                result.Message = $"SupabaseOASIS: AvatarDetail loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading avatar detail for '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var rows = await ReadCompleteRows($"oasis_avatar_details?username=eq.{Uri.EscapeDataString(username)}",
                    DeserializeList<AvatarDetailRow>, row => ParseAvatarDetailRow(row).Id, default, singleIdentity: true).ConfigureAwait(false);
                if (rows.Count == 0) { OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No avatar detail found for username '{username}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = ParseAvatarDetailRow(rows[0]); result.IsLoaded = true; result.LoadedCount = 1;
                result.Message = $"SupabaseOASIS: AvatarDetail loaded for username '{username}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading avatar detail by username '{username}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string username, int version = 0) => LoadAvatarDetailByUsernameAsync(username, version).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string email, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var rows = await ReadCompleteRows($"oasis_avatar_details?email=eq.{Uri.EscapeDataString(email)}",
                    DeserializeList<AvatarDetailRow>, row => ParseAvatarDetailRow(row).Id, default, singleIdentity: true).ConfigureAwait(false);
                if (rows.Count == 0) { OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No avatar detail found for email '{email}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = ParseAvatarDetailRow(rows[0]); result.IsLoaded = true; result.LoadedCount = 1;
                result.Message = $"SupabaseOASIS: AvatarDetail loaded for email '{email}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading avatar detail by email '{email}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string email, int version = 0) => LoadAvatarDetailByEmailAsync(email, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatarDetail>>();
            try
            {
                var rows = await ReadCompleteRows("oasis_avatar_details?select=*", DeserializeList<AvatarDetailRow>, row => ParseAvatarDetailRow(row).Id, default).ConfigureAwait(false);
                var details = rows.Select(r => ParseAvatarDetailRow(r)).Cast<IAvatarDetail>().ToList();
                result.Result = details; result.IsLoaded = true; result.LoadedCount = details.Count; result.Message = $"SupabaseOASIS: Loaded {details.Count} avatar detail(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading all avatar details: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;

        // ─── Holon saving ─────────────────────────────────────────────────────────

        public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var graph = HolonGraphWritePlan.CreateForSave(new[] { holon }, saveChildren, recursive, maxChildDepth, 0);
                var rows = graph.Nodes.Select(node =>
                {
                    var snapshot = node.Snapshot;
                    snapshot.ProviderUniqueStorageKey ??= new Dictionary<Core.Enums.ProviderType, string>();
                    snapshot.ProviderUniqueStorageKey[Core.Enums.ProviderType.SupabaseOASIS] = snapshot.Id.ToString("D");
                    return new HolonRow(snapshot.Id.ToString("D"),
                        snapshot.ParentHolonId == Guid.Empty ? null : snapshot.ParentHolonId.ToString("D"),
                        (int)snapshot.HolonType, snapshot.IsDeleted, SerializeHolonPayload(node));
                }).ToArray();
                var expected = rows.ToDictionary(row => row.id, StringComparer.Ordinal);
                using var req = CreatePostgrestRequest(HttpMethod.Post, "oasis_holons");
                req.Content = JsonContent(rows.Length == 1 ? (object)rows[0] : rows);
                req.Headers.Add("Prefer", "resolution=merge-duplicates,return=representation");
                try
                {
                    using var response = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                    response.EnsureSuccessStatusCode();
                    var acknowledged = ReadNativeRows(await ReadBoundedBody(response, default).ConfigureAwait(false));
                    if (acknowledged.Count != rows.Length || acknowledged.Any(row =>
                        !expected.Remove(row.id, out var proposed) || row != proposed))
                        throw new System.IO.InvalidDataException("Supabase acknowledgement does not match the proposed graph rows.");
                }
                catch (Exception cause)
                {
                    throw new SupabaseMutationReconciliationException(graph.Nodes[0].Snapshot.Id, cause)
                    {
                        ProposedIds = graph.Nodes.Select(node => node.Snapshot.Id).ToArray()
                    };
                }
                foreach (var node in graph.Nodes)
                {
                    node.Source.Id = node.Snapshot.Id;
                    node.Source.ParentHolonId = node.Snapshot.ParentHolonId;
                    node.Source.ProviderUniqueStorageKey ??= new Dictionary<Core.Enums.ProviderType, string>();
                    node.Source.ProviderUniqueStorageKey[Core.Enums.ProviderType.SupabaseOASIS] = node.Snapshot.Id.ToString("D");
                }
                result.Result = holon;
                result.IsSaved = true;
                result.SavedCount = graph.Nodes.Count;
                result.Message = $"SupabaseOASIS: {graph.Nodes.Count} holon(s) saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error saving holon '{holon?.Name}': {ex.Message}"); }
            return result;
        }

        private static string SerializeHolonPayload(PlannedHolonWrite node)
        {
            using var captured = JsonDocument.Parse(node.CapturedIntentJson);
            var payload = JsonSerializer.SerializeToElement(node.Snapshot, _jsonOpts).EnumerateObject()
                .ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
            foreach (var property in captured.RootElement.EnumerateObject())
            {
                if (property.Name != "$type")
                    payload.TryAdd(JsonNamingPolicy.CamelCase.ConvertName(property.Name), property.Value);
            }

            return Serialize(payload);
        }

        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var saved = new List<IHolon>(); var errors = new List<string>();
            foreach (var holon in holons)
            {
                var r = await SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).ConfigureAwait(false);
                if (r.IsError || !r.IsSaved || r.Result == null)
                {
                    errors.Add(r.Message ?? "Supabase did not acknowledge the holon save.");
                    result.Exception ??= r.Exception;
                    if (!continueOnError) break;
                }
                else
                {
                    saved.Add(r.Result);
                    result.SavedCount += r.SavedCount;
                }
            }
            result.Result = saved; result.IsError = errors.Count > 0; result.IsSaved = !result.IsError && result.SavedCount > 0;
            result.Message = errors.Count > 0 ? string.Join("; ", errors) : $"SupabaseOASIS: {saved.Count} holon(s) saved.";
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;

        // ─── Holon loading ────────────────────────────────────────────────────────

        private async Task<List<Holon>> GetHolonsByFilterAsync(string filter)
        {
            var rows = await ReadCompleteHolonRows(filter, default).ConfigureAwait(false);
            return rows.Select(ParseHolon).ToList();
        }

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var holons = await GetHolonsByFilterAsync($"id=eq.{id}").ConfigureAwait(false);
                if (holons.Count > 1 || holons.Count == 1 && holons[0].Id != id) throw new System.IO.InvalidDataException("Supabase returned unexpected primary identities.");
                if (holons.Count == 0) { OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No holon found with ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = holons[0]; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"SupabaseOASIS: Holon loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading holon '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).ConfigureAwait(false);
            var result = new OASISResult<IHolon>();
            OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: providerKey '{providerKey}' is not a valid GUID.");
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                string filter = type == HolonType.All ? "is_deleted=eq.false" : $"is_deleted=eq.false&holon_type=eq.{(int)type}";
                var holons = (await GetHolonsByFilterAsync(filter).ConfigureAwait(false)).Cast<IHolon>().ToList();
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"SupabaseOASIS: Loaded {holons.Count} holon(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading all holons: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                string filter = type == HolonType.All
                    ? $"parent_holon_id=eq.{id}&is_deleted=eq.false"
                    : $"parent_holon_id=eq.{id}&is_deleted=eq.false&holon_type=eq.{(int)type}";
                var holons = (await GetHolonsByFilterAsync(filter).ConfigureAwait(false)).Cast<IHolon>().ToList();
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"SupabaseOASIS: Loaded {holons.Count} holon(s) for parent '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: Error loading holons for parent '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).ConfigureAwait(false);
            var result = new OASISResult<IEnumerable<IHolon>>();
            OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: providerKey '{providerKey}' is not a valid GUID.");
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        // ─── Holon deletion ───────────────────────────────────────────────────────

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var loaded = await LoadHolonAsync(id, loadChildren: false).ConfigureAwait(false);
                if (loaded.IsError || loaded.Result == null) return loaded;
                if (loaded.Result.IsDeleted) { OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: No live holon found with ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                // A soft delete is one canonical acknowledged write. Keep the
                // payload and native deletion projection in agreement, with the
                // same uncertain-outcome contract as every other holon save.
                loaded.Result.DeletedDate = DateTime.UtcNow;
                var saved = await SaveHolonAsync(loaded.Result, saveChildren: false).ConfigureAwait(false);
                if (!saved.IsError && saved.IsSaved)
                {
                    saved.IsDeleted = true;
                    saved.DeletedCount = 1;
                    saved.Message = $"SupabaseOASIS: Holon '{id}' soft-deleted.";
                }
                return saved;
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<IHolon> DeleteHolon(Guid id) => DeleteHolonAsync(id).Result;

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await DeleteHolonAsync(id).ConfigureAwait(false);
            var result = new OASISResult<IHolon>();
            OASISErrorHandling.HandleError(ref result, $"SupabaseOASIS: providerKey '{providerKey}' is not a valid GUID.");
            return result;
        }

        public override OASISResult<IHolon> DeleteHolon(string providerKey) => DeleteHolonAsync(providerKey).Result;

        // ─── Search ───────────────────────────────────────────────────────────────

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        {
            var result = new OASISResult<ISearchResults>();
            try
            {
                string? query = searchParams.SearchGroups?.OfType<SearchTextGroup>().FirstOrDefault()?.SearchQuery?.ToLower();
                var all = await GetHolonsByFilterAsync("is_deleted=eq.false").ConfigureAwait(false);
                var holons = string.IsNullOrEmpty(query) ? all.Cast<IHolon>().ToList()
                    : all.Where(h => h.Name?.ToLower().Contains(query) == true || h.Description?.ToLower().Contains(query) == true).Cast<IHolon>().ToList();
                result.Result = new SearchResults { SearchResultHolons = holons, NumberOfResults = holons.Count };
                result.IsError = false; result.Message = $"SupabaseOASIS: Found {holons.Count} holon(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
            => SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;

        // ─── Metadata queries ─────────────────────────────────────────────────────

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var all = await LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).ConfigureAwait(false);
                if (all.IsError) return all;
                var holons = all.Result.Where(h => h.MetaData != null && h.MetaData.TryGetValue(metaKey, out var v) && v?.ToString() == metaValue).ToList();
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count;
                result.Message = $"SupabaseOASIS: Loaded {holons.Count} holon(s) where {metaKey}={metaValue}.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var all = await LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).ConfigureAwait(false);
                if (all.IsError) return all;
                bool IsMatch(IHolon h)
                {
                    if (h.MetaData == null) return false;
                    var checks = metaKeyValuePairs.Select(kvp => h.MetaData.TryGetValue(kvp.Key, out var v) && v?.ToString() == kvp.Value);
                    return metaKeyValuePairMatchMode == MetaKeyValuePairMatchMode.Any ? checks.Any(c => c) : checks.All(c => c);
                }
                var holons = all.Result.Where(h => IsMatch(h)).ToList();
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count;
                result.Message = $"SupabaseOASIS: Loaded {holons.Count} holon(s) matching metadata filter.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        // ─── Import / Export ──────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        {
            var saved = await SaveHolonsAsync(holons).ConfigureAwait(false);
            return new OASISResult<bool>
            {
                Result = !saved.IsError,
                IsError = saved.IsError,
                IsSaved = saved.IsSaved,
                SavedCount = saved.SavedCount,
                Exception = saved.Exception,
                Message = saved.Message
            };
        }

        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => ImportAsync(holons).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0) => await LoadAllHolonsAsync(version: version).ConfigureAwait(false);
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0) => ExportAllAsync(version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var all = await GetHolonsByFilterAsync("is_deleted=eq.false").ConfigureAwait(false);
                var holons = all.Where(h => h.CreatedByAvatarId == avatarId).Cast<IHolon>().ToList();
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"SupabaseOASIS: Exported {holons.Count} holon(s) for avatar '{avatarId}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => ExportAllDataForAvatarByIdAsync(avatarId, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
        {
            var a = await LoadAvatarByUsernameAsync(avatarUsername, version).ConfigureAwait(false);
            if (a.IsError) return AvatarLookupError<IEnumerable<IHolon>>(a);
            return await ExportAllDataForAvatarByIdAsync(a.Result.Id, version).ConfigureAwait(false);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0) => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0)
        {
            var a = await LoadAvatarByEmailAsync(avatarEmailAddress, version).ConfigureAwait(false);
            if (a.IsError) return AvatarLookupError<IEnumerable<IHolon>>(a);
            return await ExportAllDataForAvatarByIdAsync(a.Result.Id, version).ConfigureAwait(false);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0) => ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).Result;

        public bool IsVersionControlEnabled { get; set; } = false;
    }
}

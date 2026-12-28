using System;
using NextGenSoftware.OASIS.API.Core.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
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
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.FirebaseOASIS
{
    /// <summary>
    /// OASIS provider for Google Firebase Realtime Database.
    ///
    /// Uses the Firebase REST API (no Firebase SDK — pure System.Net.Http).
    /// Data layout under the database root:
    ///   /oasis_avatars/{guid}        — Avatar JSON
    ///   /oasis_avatar_details/{guid} — AvatarDetail JSON
    ///   /oasis_holons/{guid}         — Holon JSON
    ///
    /// Authentication: pass a Firebase ID token (from Firebase Auth) or a server secret.
    /// For service-account access use the database secret (Firebase console → Project settings
    /// → Service accounts → Database secrets) as the auth token.
    ///
    /// Constructor parameters:
    ///   databaseUrl  — e.g. "https://my-project-default-rtdb.firebaseio.com"
    ///   authToken    — Firebase ID token or database secret (optional for public databases)
    /// </summary>
    public partial class FirebaseOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISDBStorageProvider
    {
        private readonly HttpClient _http;
        private readonly string _baseUrl;
        private readonly string? _authToken;
        private readonly string? _databaseNamespace;

        private static readonly JsonSerializerOptions _jsonOpts = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public FirebaseOASIS(string databaseUrl, string? authToken = null)
            : this(databaseUrl, authToken, new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient()) { }

        public FirebaseOASIS(string databaseUrl, string? authToken, HttpClient httpClient, string? databaseNamespace = null)
        {
            _baseUrl = databaseUrl.TrimEnd('/');
            _authToken = authToken;
            _databaseNamespace = databaseNamespace;
            _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            ProviderName = "FirebaseOASIS";
            ProviderDescription = "Google Firebase Realtime Database provider (REST API, JSON documents)";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.FirebaseOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);
        }

        // ─── Activation ───────────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            var result = new OASISResult<bool>();
            try
            {
                // The connected status node belongs to SDK transports. Probe one
                // reserved empty identity through the actual REST contract instead.
                using var response = await _http.GetAsync(NodeUrl("/oasis_holons/" + Guid.Empty.ToString("D")));
                response.EnsureSuccessStatusCode();
                using var payload = await response.Content.ReadAsStreamAsync();
                using var probe = await JsonDocument.ParseAsync(payload);
                if (probe.RootElement.ValueKind != JsonValueKind.Null)
                    throw new InvalidOperationException("Firebase activation requires an empty reserved holon identity.");
                IsProviderActivated = true;
                result.Result = true;
                result.IsError = false;
                result.Message = "FirebaseOASIS activated — connected to Firebase Realtime Database.";
            }
            catch (Exception ex)
            {
                IsProviderActivated = false;
                result.Exception = ex;
                OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error activating provider — {ex.Message}");
            }
            return result;
        }

        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().Result;

        public override Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            IsProviderActivated = false;
            return Task.FromResult(new OASISResult<bool> { Result = true, IsError = false, Message = "FirebaseOASIS deactivated." });
        }

        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().Result;

        // ─── URL helpers ──────────────────────────────────────────────────────────

        private string NodeUrl(string path)
        {
            string url = $"{_baseUrl}{path}.json";
            if (!string.IsNullOrEmpty(_authToken))
                url += $"?auth={Uri.EscapeDataString(_authToken)}";
            if (!string.IsNullOrEmpty(_databaseNamespace))
                url += (url.Contains("?") ? "&" : "?") + "ns=" + Uri.EscapeDataString(_databaseNamespace);
            return url;
        }

        private string QueryUrl(string collection, string field, string value)
        {
            string url = $"{_baseUrl}/{collection}.json?orderBy={Uri.EscapeDataString(JsonSerializer.Serialize(field))}&equalTo={Uri.EscapeDataString(JsonSerializer.Serialize(value))}";
            if (!string.IsNullOrEmpty(_authToken))
                url += $"&auth={Uri.EscapeDataString(_authToken)}";
            if (!string.IsNullOrEmpty(_databaseNamespace))
                url += (url.Contains("?") ? "&" : "?") + "ns=" + Uri.EscapeDataString(_databaseNamespace);
            return url;
        }

        private static string Serialize(object obj) => JsonSerializer.Serialize(obj, _jsonOpts);

        private static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, _jsonOpts);

        // ─── Low-level CRUD ───────────────────────────────────────────────────────

        private async Task PutAcknowledgedAsync(string path, Guid id, JsonNode projection)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, NodeUrl(path))
            { Content = new StringContent(projection.ToJsonString(), Encoding.UTF8, "application/json") };
            try
            {
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                var acknowledged = JsonNode.Parse(await ReadFirebaseAcknowledgement(response));
                if (!JsonNode.DeepEquals(projection, acknowledged))
                    throw new System.IO.InvalidDataException("Firebase acknowledgement does not match the proposed record.");
            }
            catch (Exception cause) { throw new FirebaseMutationReconciliationException(id, cause); }
        }

        private async Task<T?> GetAsync<T>(string path)
        {
            using var response = await _http.GetAsync(NodeUrl(path));
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            if (typeof(T) == typeof(Holon))
                return (T?)(object?)ParseFirebaseHolon(Guid.Parse(path[(path.LastIndexOf('/') + 1)..]), json);
            if (typeof(T) == typeof(AvatarDetail))
                return (T?)(object?)ParseFirebaseDetail(Guid.Parse(path[(path.LastIndexOf('/') + 1)..]), JsonNode.Parse(json));
            return Deserialize<T>(json);
        }

        private async Task<List<T>> QueryByFieldAsync<T>(string collection, string field, string value)
        {
            var url = QueryUrl(collection, field, value);
            using var response = await _http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            return ReadCollection<T>(json);
        }

        private async Task<List<T>> GetAllAsync<T>(string collection)
        {
            using var response = await _http.GetAsync(NodeUrl($"/{collection}"));
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            return ReadCollection<T>(json);
        }

        private static List<T> ReadCollection<T>(string json)
        {
            var node = JsonNode.Parse(json);
            // The service represents an absent node as JSON null. Other payload
            // shapes and missing bodies are protocol errors, not empty results.
            if (node == null) return new List<T>();
            if (node is not JsonObject obj) throw new JsonException("Firebase collection must be a JSON object or null.");
            if (typeof(T) == typeof(Holon))
                return obj.Select(pair => Guid.TryParseExact(pair.Key, "D", out var id)
                    ? (T)(object)(ParseFirebaseHolon(id, pair.Value?.ToJsonString() ?? "null")
                        ?? throw new JsonException("Firebase collection record cannot be null."))
                    : throw new JsonException("Firebase collection holon key must be a canonical GUID.")).ToList();
            if (typeof(T) == typeof(AvatarDetail))
                return obj.Select(pair => Guid.TryParseExact(pair.Key, "D", out var id)
                    ? (T)(object)(ParseFirebaseDetail(id, pair.Value)
                        ?? throw new JsonException("Firebase collection detail cannot be null."))
                    : throw new JsonException("Firebase avatar detail key must be a canonical GUID.")).ToList();
            return obj.Select(kvp => kvp.Value is JsonObject value
                ? Deserialize<T>(value.ToJsonString()) ?? throw new JsonException("Firebase collection record cannot be null.")
                : throw new JsonException("Firebase collection record must be an object.")).ToList();
        }

        // ─── Avatar saving ────────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                ArgumentNullException.ThrowIfNull(avatar);
                var id = avatar.Id == Guid.Empty ? Guid.NewGuid() : avatar.Id;
                var projection = JsonSerializer.SerializeToNode(avatar, avatar.GetType(), _jsonOpts)!.AsObject();
                projection["id"] = id;
                if (projection["providerUniqueStorageKey"] is not JsonObject keys)
                {
                    keys = new JsonObject();
                    projection["providerUniqueStorageKey"] = keys;
                }
                keys["FirebaseOASIS"] = id.ToString("D");
                NativeProjection(projection);
                await PutAcknowledgedAsync($"/oasis_avatars/{id:D}", id, projection);

                avatar.Id = id;
                avatar.ProviderUniqueStorageKey ??= new Dictionary<Core.Enums.ProviderType, string>();
                avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.FirebaseOASIS] = id.ToString("D");
                result.Result = avatar;
                result.IsSaved = true;
                result.SavedCount = 1;
                result.Message = $"FirebaseOASIS: Avatar '{avatar.Username}' saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error saving avatar: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;

        // ─── Avatar loading ───────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var avatar = await GetAsync<Avatar>($"/oasis_avatars/{id}");
                if (avatar == null || avatar.IsDeleted) { OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: No avatar found with ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"FirebaseOASIS: Avatar loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading avatar by ID '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var avatars = await QueryByFieldAsync<Avatar>("oasis_avatars", "username", username);
                var live = avatars.Where(a => !a.IsDeleted).Take(2).ToList();
                if (live.Count > 1) throw new StorageIdentityAmbiguousException();
                var avatar = live.SingleOrDefault();
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: No avatar found with username '{username}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"FirebaseOASIS: Avatar loaded for username '{username}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading avatar by username '{username}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByUsername(string username, int version = 0) => LoadAvatarByUsernameAsync(username, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var avatars = await QueryByFieldAsync<Avatar>("oasis_avatars", "email", avatarEmail);
                var live = avatars.Where(a => !a.IsDeleted).Take(2).ToList();
                if (live.Count > 1) throw new StorageIdentityAmbiguousException();
                var avatar = live.SingleOrDefault();
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: No avatar found with email '{avatarEmail}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = avatar; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"FirebaseOASIS: Avatar loaded for email '{avatarEmail}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading avatar by email '{avatarEmail}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadAvatarAsync(id, version);
            var result = new OASISResult<IAvatar>();
            OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: providerKey '{providerKey}' is not a valid GUID.");
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => LoadAvatarByProviderKeyAsync(providerKey, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            try
            {
                var all = await GetAllAsync<Avatar>("oasis_avatars");
                var avatars = all.Where(a => !a.IsDeleted).Cast<IAvatar>().ToList();
                result.Result = avatars; result.IsLoaded = true; result.LoadedCount = avatars.Count; result.Message = $"FirebaseOASIS: Loaded {avatars.Count} avatar(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading all avatars: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;

        // ─── Avatar deletion ──────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                var url = NodeUrl($"/oasis_avatars/{id:D}");
                using var lookup = new HttpRequestMessage(HttpMethod.Get, url);
                lookup.Headers.Add("X-Firebase-ETag", "true");
                using var observed = await _http.SendAsync(lookup);
                observed.EnsureSuccessStatusCode();
                var avatar = JsonNode.Parse(await ReadFirebaseAcknowledgement(observed));
                if (avatar == null || softDelete && avatar["isDeleted"]?.GetValue<bool>() == true)
                {
                    OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Avatar '{id}' not found.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                    return result;
                }
                if (avatar["id"]?.GetValue<Guid>() != id)
                    throw new System.IO.InvalidDataException("Firebase did not return the requested avatar identity.");

                if (softDelete)
                {
                    avatar["deletedDate"] = DateTime.UtcNow;
                    avatar["isDeleted"] = true;
                }
                var avatarTag = ReadStrongRevisionTag(observed);
                var detailRemoved = false;
                if (!softDelete)
                {
                    var detailUrl = NodeUrl($"/oasis_avatar_details/{id:D}");
                    using var detailLookup = new HttpRequestMessage(HttpMethod.Get, detailUrl);
                    detailLookup.Headers.Add("X-Firebase-ETag", "true");
                    using var detailObserved = await _http.SendAsync(detailLookup, HttpCompletionOption.ResponseHeadersRead);
                    detailObserved.EnsureSuccessStatusCode();
                    var detailJson = await ReadFirebaseAcknowledgement(detailObserved);
                    if (ParseFirebaseDetail(id, JsonNode.Parse(detailJson)) != null)
                    {
                        await WriteConditionalDeletionAsync(detailUrl, ReadStrongRevisionTag(detailObserved), id, null);
                        detailRemoved = true;
                    }
                }

                try
                {
                    await WriteConditionalDeletionAsync(url, avatarTag, id, softDelete ? avatar : null);
                }
                catch (Exception cause) when (detailRemoved && cause is not INativeMutationReconciliationRequired)
                {
                    // The detail deletion committed, while the avatar delete did not.
                    throw new FirebaseMutationReconciliationException(id, cause);
                }

                result.Result = true;
                result.IsDeleted = true;
                result.DeletedCount = 1;
                result.Message = $"FirebaseOASIS: Avatar '{id}' {(softDelete ? "soft" : "hard")}-deleted.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error deleting avatar '{id}': {ex.Message}"); }
            return result;
        }

        private async Task WriteConditionalDeletionAsync(string url, string etag,
            Guid id, JsonNode? tombstone)
        {
            using var mutation = new HttpRequestMessage(tombstone == null ? HttpMethod.Delete : HttpMethod.Put, url);
            if (!mutation.Headers.TryAddWithoutValidation("If-Match", etag))
                throw new System.IO.InvalidDataException("Firebase revision tag could not be attached to the conditional request.");
            if (tombstone != null)
                mutation.Content = new StringContent(tombstone.ToJsonString(), Encoding.UTF8, "application/json");

            try
            {
                using var response = await _http.SendAsync(mutation, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                var acknowledgement = JsonNode.Parse(await ReadFirebaseAcknowledgement(response));
                if (!JsonNode.DeepEquals(tombstone, acknowledgement))
                    throw new System.IO.InvalidDataException("Firebase did not acknowledge the requested deletion.");
            }
            catch (Exception cause) when (cause is not HttpRequestException
                { StatusCode: System.Net.HttpStatusCode.PreconditionFailed })
            {
                throw new FirebaseMutationReconciliationException(id, cause);
            }
        }

        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;

        private static OASISResult<T> AvatarLookupError<T>(OASISResult<IAvatar> lookup) => new()
        {
            IsError = true,
            ErrorCode = lookup.ErrorCode,
            ErrorCount = lookup.ErrorCount,
            Exception = lookup.Exception,
            Message = lookup.Message
        };

        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string username, bool softDelete = true)
        {
            var loaded = await LoadAvatarByUsernameAsync(username);
            if (loaded.IsError)
                return AvatarLookupError<bool>(loaded);
            return await DeleteAvatarAsync(loaded.Result.Id, softDelete);
        }

        public override OASISResult<bool> DeleteAvatarByUsername(string username, bool softDelete = true) => DeleteAvatarByUsernameAsync(username, softDelete).Result;

        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string email, bool softDelete = true)
        {
            var loaded = await LoadAvatarByEmailAsync(email);
            if (loaded.IsError)
                return AvatarLookupError<bool>(loaded);
            return await DeleteAvatarAsync(loaded.Result.Id, softDelete);
        }

        public override OASISResult<bool> DeleteAvatarByEmail(string email, bool softDelete = true) => DeleteAvatarByEmailAsync(email, softDelete).Result;

        public override Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true)
            => GuidProviderKeyDeletion.DeleteAvatarAsync(providerKey, softDelete, DeleteAvatarAsync);

        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) => DeleteAvatarAsync(providerKey, softDelete).Result;

        // ─── AvatarDetail ─────────────────────────────────────────────────────────

        private static AvatarDetail? ParseFirebaseDetail(Guid id, JsonNode? node)
        {
            if (node == null) return null;
            if (node is not JsonObject row)
                throw new JsonException("Firebase avatar detail must be an object.");
            var json = row.TryGetPropertyValue("canonicalDetail", out var payload)
                ? payload?.GetValue<string>() ?? throw new JsonException("Firebase avatar detail payload is missing.")
                : row.ToJsonString();
            var detail = StoredRecordJson.Deserialize<AvatarDetail>(json);
            if (detail == null || detail.Id != id)
                throw new JsonException("Firebase avatar detail identity differs from its key.");
            return detail;
        }

        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatarDetail)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                ArgumentNullException.ThrowIfNull(avatarDetail);
                var id = avatarDetail.Id == Guid.Empty ? Guid.NewGuid() : avatarDetail.Id;
                var detail = StoredRecordJson.Project<AvatarDetail>(avatarDetail);
                detail.Id = id;
                var row = new JsonObject
                {
                    ["id"] = id,
                    ["username"] = detail.Username ?? "",
                    ["email"] = detail.Email ?? "",
                    ["canonicalDetail"] = StoredRecordJson.Serialize(detail)
                };
                await PutAcknowledgedAsync($"/oasis_avatar_details/{id:D}", id, row);
                avatarDetail.Id = id;
                result.Result = avatarDetail; result.IsSaved = true; result.SavedCount = 1; result.Message = "FirebaseOASIS: AvatarDetail saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error saving avatar detail: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail) => SaveAvatarDetailAsync(avatarDetail).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var detail = await GetAsync<AvatarDetail>($"/oasis_avatar_details/{id}");
                if (detail == null) { OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: No avatar detail found for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = detail; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"FirebaseOASIS: AvatarDetail loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading avatar detail for '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var details = await QueryByFieldAsync<AvatarDetail>("oasis_avatar_details", "username", username);
                if (details.Count > 1) throw new StorageIdentityAmbiguousException();
                var detail = details.SingleOrDefault();
                if (detail == null) { OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: No avatar detail found for username '{username}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = detail; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"FirebaseOASIS: AvatarDetail loaded for username '{username}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading avatar detail by username '{username}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string username, int version = 0) => LoadAvatarDetailByUsernameAsync(username, version).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string email, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                var details = await QueryByFieldAsync<AvatarDetail>("oasis_avatar_details", "email", email);
                if (details.Count > 1) throw new StorageIdentityAmbiguousException();
                var detail = details.SingleOrDefault();
                if (detail == null) { OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: No avatar detail found for email '{email}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = detail; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"FirebaseOASIS: AvatarDetail loaded for email '{email}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading avatar detail by email '{email}': {ex.Message}"); if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity; }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string email, int version = 0) => LoadAvatarDetailByEmailAsync(email, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatarDetail>>();
            try
            {
                var all = await GetAllAsync<AvatarDetail>("oasis_avatar_details");
                result.Result = all.Cast<IAvatarDetail>().ToList(); result.IsLoaded = true; result.LoadedCount = all.Count;
                result.Message = $"FirebaseOASIS: Loaded {all.Count} avatar detail(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading all avatar details: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;

        // ─── Holon saving ─────────────────────────────────────────────────────────

        public override Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonGraphAsync(holon, saveChildren, recursive, maxChildDepth, 0);

        private async Task<OASISResult<IHolon>> SaveHolonGraphAsync(IHolon holon, bool saveChildren, bool recursive, int maxChildDepth, int currentChildDepth)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var plan = HolonGraphWritePlan.CreateForSave(new[] { holon }, saveChildren, recursive, maxChildDepth, currentChildDepth);
                var rows = new JsonObject();
                foreach (var node in plan.Nodes)
                {
                    var snapshot = node.Snapshot;
                    var keys = snapshot.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
                    keys[Core.Enums.ProviderType.FirebaseOASIS] = snapshot.Id.ToString("D");

                    var projection = JsonSerializer.SerializeToNode(node.Source, node.Source.GetType(), HolonRowJsonOptions)!.AsObject();
                    projection["id"] = snapshot.Id;
                    projection["parentHolonId"] = snapshot.ParentHolonId;
                    projection["providerUniqueStorageKey"] = JsonSerializer.SerializeToNode(keys, _jsonOpts);
                    NativeProjection(projection);
                    rows.Add(snapshot.Id.ToString("D"), projection);
                }

                var rootId = plan.Nodes[0].Snapshot.Id;
                var singleRow = rows.Count == 1;
                var payload = singleRow ? rows[rootId.ToString("D")]! : rows;
                var path = singleRow ? $"/oasis_holons/{rootId:D}" : "/oasis_holons";
                // Firebase applies all child updates in a single PATCH atomically.
                using var request = new HttpRequestMessage(singleRow ? HttpMethod.Put : HttpMethod.Patch, NodeUrl(path))
                { Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json") };
                try
                {
                    using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                    if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Firebase rejected the holon write with {(int)response.StatusCode} {response.StatusCode}: {await response.Content.ReadAsStringAsync()}", null, response.StatusCode);
                    var acknowledged = JsonNode.Parse(await ReadFirebaseAcknowledgement(response));
                    if (!JsonNode.DeepEquals(payload, acknowledged))
                        throw new System.IO.InvalidDataException("Firebase acknowledgement differs from the proposed holon write.");
                    foreach (var node in plan.Nodes)
                    {
                        var id = node.Snapshot.Id;
                        var row = singleRow ? acknowledged : acknowledged?[id.ToString("D")];
                        if (row == null || ParseFirebaseHolon(id, row.ToJsonString()) == null)
                            throw new System.IO.InvalidDataException("Firebase acknowledgement is missing a proposed holon identity.");
                    }
                }
                catch (Exception cause)
                {
                    throw new FirebaseMutationReconciliationException(rootId, cause)
                    { ProposedIds = plan.Nodes.Select(node => node.Snapshot.Id).ToArray() };
                }

                foreach (var node in plan.Nodes)
                {
                    node.Source.Id = node.Snapshot.Id;
                    node.Source.ParentHolonId = node.Snapshot.ParentHolonId;
                    node.Source.ProviderUniqueStorageKey = node.Snapshot.ProviderUniqueStorageKey;
                }
                result.Result = holon;
                result.IsSaved = true;
                result.SavedCount = plan.Nodes.Count;
                result.Message = $"FirebaseOASIS: {result.SavedCount} holon(s) saved.";
            }
            catch (Exception ex)
            {
                result.Exception = ex;
                if (ex is FirebaseRepresentationException) result.ErrorCode = "FIREBASE_REPRESENTATION_UNSUPPORTED";
                OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error saving holon '{holon?.Name}': {ex.Message}{(ex.InnerException == null ? "" : " Cause: " + ex.InnerException.Message)}");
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
            foreach (var holon in holons)
            {
                var r = await SaveHolonGraphAsync(holon, saveChildren, recursive, maxChildDepth, curentChildDepth);
                if (r.IsError)
                {
                    errors.Add(r.Message);
                    var needsReconciliation = r.Exception is INativeMutationReconciliationRequired;
                    if (result.Exception == null || needsReconciliation)
                    {
                        result.Exception = r.Exception;
                        result.ErrorCode = r.ErrorCode;
                    }
                    if (!continueOnError || needsReconciliation) break;
                }
                else if (r.IsSaved && r.Result != null)
                {
                    saved.Add(r.Result);
                    result.SavedCount += r.SavedCount;
                }
            }
            result.Result = saved;
            result.IsSaved = saved.Count > 0;
            result.IsError = errors.Count > 0;
            result.ErrorCount = errors.Count;
            result.Message = errors.Count > 0 ? string.Join("; ", errors) : $"FirebaseOASIS: {result.SavedCount} holon(s) saved.";
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;

        // ─── Holon loading ────────────────────────────────────────────────────────

        private async Task ExpandHolonChildrenAsync(IEnumerable<IHolon> roots, bool loadChildren,
            bool recursive, int maxChildDepth, long currentChildDepth)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(maxChildDepth);
            ArgumentOutOfRangeException.ThrowIfNegative(currentChildDepth);

            foreach (var root in roots)
                await ExpandAsync(root, currentChildDepth, new HashSet<Guid>());

            async Task ExpandAsync(IHolon row, long depth, HashSet<Guid> ancestors)
            {
                if (!loadChildren || (maxChildDepth != 0 && depth >= maxChildDepth) ||
                    (!recursive && depth != currentChildDepth))
                {
                    HolonChangeTracking.MarkIncompleteChildSelection(row);
                    return;
                }

                ancestors.Add(row.Id);
                var children = await QueryByFieldAsync<Holon>("oasis_holons", "parentHolonId", row.Id.ToString("D"));
                foreach (var child in children.Where(child => !child.IsDeleted))
                {
                    if (child.ParentHolonId != row.Id || ancestors.Contains(child.Id))
                        throw new System.IO.InvalidDataException("Firebase child query returned an invalid parent link or cycle.");

                    await ExpandAsync(child, depth + 1, ancestors);
                    row.Children.Add(child);
                }
                ancestors.Remove(row.Id);
            }
        }

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var holon = await GetAsync<Holon>($"/oasis_holons/{id}");
                if (holon == null || holon.IsDeleted) { OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: No holon found with ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                await ExpandHolonChildrenAsync(new[] { holon }, loadChildren, recursive, maxChildDepth, 0);
                result.Result = holon; result.IsLoaded = true; result.LoadedCount = 1; result.Message = $"FirebaseOASIS: Holon loaded for ID '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading holon '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version);
            var result = new OASISResult<IHolon>();
            OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: providerKey '{providerKey}' is not a valid GUID.");
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var all = await GetAllAsync<Holon>("oasis_holons");
                var holons = (type == HolonType.All ? all.Where(h => !h.IsDeleted) : all.Where(h => !h.IsDeleted && h.HolonType == type)).Cast<IHolon>().ToList();
                await ExpandHolonChildrenAsync(holons, loadChildren, recursive, maxChildDepth, curentChildDepth);
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"FirebaseOASIS: Loaded {holons.Count} holon(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading all holons: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var all = await QueryByFieldAsync<Holon>("oasis_holons", "parentHolonId", id.ToString());
                var holons = (type == HolonType.All ? all.Where(h => !h.IsDeleted) : all.Where(h => !h.IsDeleted && h.HolonType == type)).Cast<IHolon>().ToList();
                await ExpandHolonChildrenAsync(holons, loadChildren, recursive, maxChildDepth, (long)curentChildDepth + 1);
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"FirebaseOASIS: Loaded {holons.Count} holon(s) for parent '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Error loading holons for parent '{id}': {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
            var result = new OASISResult<IEnumerable<IHolon>>();
            OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: providerKey '{providerKey}' is not a valid GUID.");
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
                var url = NodeUrl($"/oasis_holons/{id:D}");
                using var lookup = new HttpRequestMessage(HttpMethod.Get, url);
                lookup.Headers.Add("X-Firebase-ETag", "true");
                using var observed = await _http.SendAsync(lookup, HttpCompletionOption.ResponseHeadersRead);
                observed.EnsureSuccessStatusCode();
                var storedJson = await ReadFirebaseAcknowledgement(observed);
                var holon = ParseFirebaseHolon(id, storedJson);
                if (holon == null || holon.IsDeleted)
                {
                    OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: Holon '{id}' not found.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                    return result;
                }
                var etag = ReadStrongRevisionTag(observed);

                var row = JsonNode.Parse(storedJson)!.AsObject();
                holon.DeletedDate = DateTime.UtcNow; NextGenSoftware.OASIS.API.Core.Holons.OChain.OChainStamper.StampDeletion(holon);
                row["deletedDate"] = holon.DeletedDate;
                row["isDeleted"] = true;
                // Only these fields are written back, so the OCHAIN stamp of the deletion has to be written with them.
                if (row["metaData"] is JsonObject metadata)
                    foreach (var key in new[] { NextGenSoftware.OASIS.API.Core.Holons.OChain.OChainStamp.MetadataKey, NextGenSoftware.OASIS.API.Core.Holons.OChain.OChainStamp.WindowKey })
                        if (metadata.ContainsKey(key) && holon.MetaData?.TryGetValue(key, out var stamp) == true) metadata[key] = stamp?.ToString();
                await WriteConditionalDeletionAsync(url, etag, id, row);

                result.Result = holon;
                result.IsDeleted = true;
                result.DeletedCount = 1;
                result.Message = "Firebase holon soft-deleted.";
                return result;
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<IHolon> DeleteHolon(Guid id) => DeleteHolonAsync(id).Result;

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey)
        {
            if (Guid.TryParse(providerKey, out Guid id)) return await DeleteHolonAsync(id);
            var result = new OASISResult<IHolon>();
            OASISErrorHandling.HandleError(ref result, $"FirebaseOASIS: providerKey '{providerKey}' is not a valid GUID.");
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
                var all = await GetAllAsync<Holon>("oasis_holons");
                var holons = all.Where(h => !h.IsDeleted && (string.IsNullOrEmpty(query) ||
                    (h.Name?.ToLower().Contains(query) == true) ||
                    (h.Description?.ToLower().Contains(query) == true))).Cast<IHolon>().ToList();
                result.Result = new SearchResults { SearchResultHolons = holons, NumberOfResults = holons.Count };
                result.IsError = false; result.Message = $"FirebaseOASIS: Found {holons.Count} holon(s).";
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
                var all = await GetAllAsync<Holon>("oasis_holons");
                var holons = all.Where(h => !h.IsDeleted &&
                    h.MetaData != null &&
                    h.MetaData.TryGetValue(metaKey, out var val) && val?.ToString() == metaValue &&
                    (type == HolonType.All || h.HolonType == type)).Cast<IHolon>().ToList();
                await ExpandHolonChildrenAsync(holons, loadChildren, recursive, maxChildDepth, curentChildDepth);
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count;
                result.Message = $"FirebaseOASIS: Loaded {holons.Count} holon(s) where {metaKey}={metaValue}.";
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
                var all = await GetAllAsync<Holon>("oasis_holons");
                bool IsMatch(Holon h)
                {
                    if (h.MetaData == null) return false;
                    var checks = metaKeyValuePairs.Select(kvp => h.MetaData.TryGetValue(kvp.Key, out var v) && v?.ToString() == kvp.Value);
                    return metaKeyValuePairMatchMode == MetaKeyValuePairMatchMode.Any ? checks.Any(c => c) : checks.All(c => c);
                }
                var holons = all.Where(h => !h.IsDeleted && IsMatch(h) && (type == HolonType.All || h.HolonType == type)).Cast<IHolon>().ToList();
                await ExpandHolonChildrenAsync(holons, loadChildren, recursive, maxChildDepth, curentChildDepth);
                result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count;
                result.Message = $"FirebaseOASIS: Loaded {holons.Count} holon(s) matching metadata filter.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        // ─── Import / Export ──────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        {
            var saved = await SaveHolonsAsync(holons);
            return new OASISResult<bool>
            {
                Result = !saved.IsError,
                IsSaved = saved.IsSaved,
                SavedCount = saved.SavedCount,
                IsError = saved.IsError,
                ErrorCount = saved.ErrorCount,
                ErrorCode = saved.ErrorCode,
                Exception = saved.Exception,
                Message = saved.Message
            };
        }

        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => ImportAsync(holons).Result;

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0)
            => ExportLiveHolonsAsync();

        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0) => ExportAllAsync(version).Result;

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
            => ExportLiveHolonsAsync(avatarId);

        private async Task<OASISResult<IEnumerable<IHolon>>> ExportLiveHolonsAsync(Guid? ownerId = null)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var rows = await GetAllAsync<Holon>("oasis_holons");
                var holons = rows.Where(row => !row.IsDeleted &&
                    (!ownerId.HasValue || row.CreatedByAvatarId == ownerId.Value)).Cast<IHolon>().ToList();
                result.Result = holons;
                result.IsLoaded = true;
                result.LoadedCount = holons.Count;
                result.Message = $"FirebaseOASIS: Exported {holons.Count} holon(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => ExportAllDataForAvatarByIdAsync(avatarId, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
        {
            var avatarResult = await LoadAvatarByUsernameAsync(avatarUsername);
            if (avatarResult.IsError)
                return AvatarLookupError<IEnumerable<IHolon>>(avatarResult);
            return await ExportAllDataForAvatarByIdAsync(avatarResult.Result.Id, version);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0) => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0)
        {
            var avatarResult = await LoadAvatarByEmailAsync(avatarEmailAddress);
            if (avatarResult.IsError)
                return AvatarLookupError<IEnumerable<IHolon>>(avatarResult);
            return await ExportAllDataForAvatarByIdAsync(avatarResult.Result.Id, version);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0) => ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).Result;

        public bool IsVersionControlEnabled { get; set; } = false;
    }
}

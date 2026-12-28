using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using SurrealDb.Net;
using SurrealDb.Net.Models;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS
{
    /// <summary>
    /// OASIS provider for SurrealDB — multi-model database (document + graph + relational)
    /// via the official SurrealDb.Net SDK.
    ///
    /// SurrealDB stores OASIS data as records in three tables:
    ///   oasis_avatars, oasis_avatar_details, oasis_holons
    ///
    /// The SDK serialises/deserialises records directly; this provider wraps the OASIS
    /// Avatar/Holon types in thin envelope records that carry the full JSON blob alongside
    /// indexed lookup fields (username, email, etc.).
    ///
    /// Constructor parameters:
    ///   endpoint  — SurrealDB WebSocket or HTTP endpoint, e.g. "ws://localhost:8000/rpc"
    ///               or "https://cloud.surrealdb.com/rpc"
    ///   username  — SurrealDB username (root or namespace-level)
    ///   password  — SurrealDB password
    ///   ns        — SurrealDB namespace (e.g. "oasis")
    ///   db        — SurrealDB database (e.g. "oasis")
    /// </summary>
    public partial class SurrealDBOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISDBStorageProvider
    {
        private readonly string _endpoint;
        private readonly string _username;
        private readonly string _password;
        private readonly string _ns;
        private readonly string _db;
        private readonly string _authLevel;

        private static readonly JsonSerializerOptions _jsonOpts = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public SurrealDBOASIS(string endpoint, string username, string password, string ns = "oasis", string db = "oasis")
            : this(endpoint, username, password, ns, db, "Root") { }

        private SurrealDBOASIS(string endpoint, string username, string password, string ns, string db, string authLevel)
        {
            _endpoint = endpoint;
            _username = username;
            _password = password;
            _ns = ns;
            _db = db;
            _authLevel = authLevel;
            ProviderName = "SurrealDBOASIS";
            ProviderDescription = "SurrealDB provider (multi-model document/graph/relational via SurrealDb.Net SDK)";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.SurrealDBOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);
        }

        private async Task<SurrealDbClient> GetClientAsync(CancellationToken cancellationToken = default)
        {
            var client = new SurrealDbClient(new SurrealDbOptions
            {
                Endpoint = _endpoint, Namespace = _ns, Database = _db,
                Username = _username, Password = _password, AuthLevel = _authLevel
            });
            try
            {
                await client.Connect(cancellationToken);
                return client;
            }
            catch
            {
                await client.DisposeAsync();
                throw;
            }
        }

        // Canonical OASIS record JSON keeps concrete types for interface members and skips holon navigation.
        private static string Ser(object obj) => NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.Serialize(obj);
        private static T? Des<T>(string? json) => json == null ? default : NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<T>(json);

        // ─── Record envelope ──────────────────────────────────────────────────────
        // SurrealDB records need a record id. SurrealDb.Net 1.0 models this as
        // StringRecordId ("table:id"); the pre-1.0 previews called it Thing. We use the OASIS GUID as the record id.

        private class AvatarRecord : SurrealDb.Net.Models.Record
        {
            public string? Username { get; set; }
            public string? Email { get; set; }
            public bool IsDeleted { get; set; }
            public string? DataJson { get; set; }
        }

        private class DetailRecord : SurrealDb.Net.Models.Record
        {
            public string? Username { get; set; }
            public string? Email { get; set; }
            public string? DataJson { get; set; }
        }

        private class HolonRecord : SurrealDb.Net.Models.Record
        {
            public string? ParentHolonId { get; set; }
            public int HolonType { get; set; }
            public bool IsDeleted { get; set; }
            public string? DataJson { get; set; }
        }

        // ─── Activation ───────────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        {
            var result = new OASISResult<bool>();
            try
            {
                // Activation state belongs to the acknowledged configured connection.
                IsProviderActivated = false;
                await using var client = await GetClientAsync();
                var schema = await client.RawQuery("DEFINE TABLE IF NOT EXISTS oasis_holons SCHEMALESS; DEFINE TABLE IF NOT EXISTS oasis_avatars SCHEMALESS; DEFINE TABLE IF NOT EXISTS oasis_avatar_details SCHEMALESS;");
                schema.EnsureAllOks();
                IsProviderActivated = true;
                result.Result = true; result.IsError = false;
                result.Message = "SurrealDBOASIS activated — connected to SurrealDB.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: Error activating — {ex.Message}"); }
            return result;
        }

        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().Result;
        public override Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            IsProviderActivated = false;
            return Task.FromResult(new OASISResult<bool> { Result = true, Message = "SurrealDBOASIS deactivated." });
        }
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().Result;

        // ─── Avatar saving ────────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                if (avatar.Id == Guid.Empty) avatar.Id = Guid.NewGuid();
                if (avatar.ProviderUniqueStorageKey == null) avatar.ProviderUniqueStorageKey = new Dictionary<Core.Enums.ProviderType, string>();
                avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.SurrealDBOASIS] = avatar.Id.ToString();
                await using var client = await GetClientAsync();
                var rec = new AvatarRecord { Id = SurrealDb.Net.Models.RecordId.From("oasis_avatars", avatar.Id.ToString()), Username = avatar.Username, Email = avatar.Email, IsDeleted = avatar.IsDeleted, DataJson = Ser(avatar) };
                await client.Upsert(rec);
                result.Result = avatar; result.IsError = false; result.IsSaved = true; result.SavedCount = 1; result.Message = $"SurrealDBOASIS: Avatar '{avatar.Username}' saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: Error saving avatar: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;

        // ─── Avatar loading ───────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                await using var client = await GetClientAsync();
                var rec = await client.Select<AvatarRecord>(RecordId.From("oasis_avatars", id.ToString("D")));
                if (rec == null || rec.IsDeleted) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: No avatar for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                var avatar = Des<Avatar>(rec.DataJson);
                if (avatar == null) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: Failed to deserialise avatar '{id}'."); return result; }
                result.Result = avatar; result.IsError = false; result.IsLoaded = true; result.LoadedCount = 1; result.Message = "SurrealDBOASIS: loaded.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;

        private async Task<Avatar?> ScanAvatarsAsync(Func<AvatarRecord, bool> predicate)
        {
            await using var client = await GetClientAsync();
            var all = await client.Select<AvatarRecord>("oasis_avatars");
            var rec = all.FirstOrDefault(r => !r.IsDeleted && predicate(r));
            return rec == null ? null : Des<Avatar>(rec.DataJson);
        }

        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string username, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var a = await ScanAvatarsAsync(r => r.Username == username);
                if (a == null) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: No avatar for username '{username}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = a; result.IsError = false; result.IsLoaded = true; result.LoadedCount = 1; result.Message = "SurrealDBOASIS: loaded.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByUsername(string username, int version = 0) => LoadAvatarByUsernameAsync(username, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
        {
            var result = new OASISResult<IAvatar>();
            try
            {
                var a = await ScanAvatarsAsync(r => r.Email == avatarEmail);
                if (a == null) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: No avatar for email '{avatarEmail}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                result.Result = a; result.IsError = false; result.IsLoaded = true; result.LoadedCount = 1; result.Message = "SurrealDBOASIS: loaded.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string pk, int version = 0)
        { if (Guid.TryParse(pk, out Guid id)) return await LoadAvatarAsync(id, version); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, $"SurrealDBOASIS: Invalid GUID '{pk}'."); return r; }

        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string pk, int version = 0) => LoadAvatarByProviderKeyAsync(pk, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            try
            {
                await using var client = await GetClientAsync();
                var all = await client.Select<AvatarRecord>("oasis_avatars");
                var avatars = all.Where(r => !r.IsDeleted).Select(r => Des<Avatar>(r.DataJson)).Where(a => a != null).Cast<IAvatar>().ToList();
                result.Result = avatars; result.IsError = false; result.IsLoaded = true; result.LoadedCount = avatars.Count; result.Message = $"SurrealDBOASIS: Loaded {avatars.Count} avatar(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;

        // ─── Avatar deletion ──────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                await using var client = await GetClientAsync();
                var rec = await client.Select<AvatarRecord>(RecordId.From("oasis_avatars", id.ToString("D")));
                if (rec == null) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: Avatar '{id}' not found."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                if (softDelete)
                {
                    var av = Des<Avatar>(rec.DataJson) ?? throw new InvalidDataException($"Stored avatar '{id}' could not be read.");
                    av.DeletedDate = DateTime.UtcNow;
                    var saved = await SaveAvatarAsync(av);
                    if (saved.IsError || !saved.IsSaved) { OASISErrorHandling.HandleError(ref result, saved.Message); return result; }
                }
                else
                {
                    await client.Delete(RecordId.From("oasis_avatars", id.ToString("D")));
                    await client.Delete(RecordId.From("oasis_avatar_details", id.ToString("D")));
                }
                result.Result = true; result.IsError = false; result.IsDeleted = true; result.DeletedCount = 1; result.Message = $"SurrealDBOASIS: Avatar '{id}' deleted.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string u, bool softDelete = true) { var a = await LoadAvatarByUsernameAsync(u); if (a.IsError || a.Result == null) { var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, $"SurrealDBOASIS: Avatar '{u}' not found."); return r; } return await DeleteAvatarAsync(a.Result.Id, softDelete); }
        public override OASISResult<bool> DeleteAvatarByUsername(string u, bool softDelete = true) => DeleteAvatarByUsernameAsync(u, softDelete).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string e, bool softDelete = true) { var a = await LoadAvatarByEmailAsync(e); if (a.IsError || a.Result == null) { var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "SurrealDBOASIS: Not found."); return r; } return await DeleteAvatarAsync(a.Result.Id, softDelete); }
        public override OASISResult<bool> DeleteAvatarByEmail(string e, bool softDelete = true) => DeleteAvatarByEmailAsync(e, softDelete).Result;
        public override Task<OASISResult<bool>> DeleteAvatarAsync(string pk, bool softDelete = true)
            => GuidProviderKeyDeletion.DeleteAvatarAsync(pk, softDelete, DeleteAvatarAsync);
        public override OASISResult<bool> DeleteAvatar(string pk, bool softDelete = true) => DeleteAvatarAsync(pk, softDelete).Result;

        // ─── AvatarDetail ─────────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail d)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                if (d.Id == Guid.Empty) d.Id = Guid.NewGuid();
                await using var client = await GetClientAsync();
                var rec = new DetailRecord { Id = SurrealDb.Net.Models.RecordId.From("oasis_avatar_details", d.Id.ToString()), Username = d.Username, Email = d.Email, DataJson = NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.Serialize(d) };
                await client.Upsert(rec);
                result.Result = d; result.IsError = false; result.IsSaved = true; result.SavedCount = 1; result.Message = "SurrealDBOASIS: AvatarDetail saved.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail d) => SaveAvatarDetailAsync(d).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try
            {
                await using var client = await GetClientAsync();
                var rec = await client.Select<DetailRecord>(RecordId.From("oasis_avatar_details", id.ToString("D")));
                if (rec == null) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: No detail for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                var d = NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<AvatarDetail>(rec.DataJson); if (d == null) { OASISErrorHandling.HandleError(ref result, "SurrealDBOASIS: Deserialise failed."); return result; }
                result.Result = d; result.IsError = false; result.IsLoaded = true; result.LoadedCount = 1; result.Message = "SurrealDBOASIS: loaded.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;

        private async Task<AvatarDetail?> ScanDetailsAsync(Func<DetailRecord, bool> predicate)
        {
            await using var client = await GetClientAsync();
            var all = await client.Select<DetailRecord>("oasis_avatar_details");
            var rec = all.FirstOrDefault(predicate);
            return rec == null ? null : NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<AvatarDetail>(rec.DataJson);
        }

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string u, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try { var d = await ScanDetailsAsync(r => r.Username == u); if (d == null) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: No detail for username '{u}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; } result.Result = d; result.IsError = false; result.IsLoaded = true; result.LoadedCount = 1; result.Message = "SurrealDBOASIS: loaded."; }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string u, int version = 0) => LoadAvatarDetailByUsernameAsync(u, version).Result;

        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string e, int version = 0)
        {
            var result = new OASISResult<IAvatarDetail>();
            try { var d = await ScanDetailsAsync(r => r.Email == e); if (d == null) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: No detail for email '{e}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; } result.Result = d; result.IsError = false; result.IsLoaded = true; result.LoadedCount = 1; result.Message = "SurrealDBOASIS: loaded."; }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string e, int version = 0) => LoadAvatarDetailByEmailAsync(e, version).Result;

        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatarDetail>>();
            try
            {
                await using var client = await GetClientAsync();
                var all = await client.Select<DetailRecord>("oasis_avatar_details");
                var details = all.Select(r => NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<AvatarDetail>(r.DataJson)).Where(d => d != null).Cast<IAvatarDetail>().ToList();
                result.Result = details; result.IsError = false; result.IsLoaded = true; result.LoadedCount = details.Count; result.Message = $"SurrealDBOASIS: Loaded {details.Count} detail(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;

        // ─── Holon saving ─────────────────────────────────────────────────────────

        public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                if (holon == null) throw new ArgumentNullException(nameof(holon));
                var id = holon.Id == Guid.Empty ? Guid.NewGuid() : holon.Id;
                var keys = holon.ProviderUniqueStorageKey == null
                    ? new Dictionary<Core.Enums.ProviderType, string>()
                    : new Dictionary<Core.Enums.ProviderType, string>(holon.ProviderUniqueStorageKey);
                keys[Core.Enums.ProviderType.SurrealDBOASIS] = id.ToString("D");

                // Stage the wire identity without changing the caller before native acknowledgement.
                var payload = System.Text.Json.Nodes.JsonNode.Parse(Ser(holon))!.AsObject();
                payload["Id"] = id.ToString("D");
                payload["ProviderUniqueStorageKey"] = JsonSerializer.SerializeToNode(keys);
                var rec = new HolonRecord
                {
                    Id = SurrealDb.Net.Models.RecordId.From("oasis_holons", id.ToString("D")),
                    ParentHolonId = holon.ParentHolonId.ToString(),
                    HolonType = (int)holon.HolonType,
                    IsDeleted = holon.IsDeleted,
                    DataJson = payload.ToJsonString()
                };
                await using var client = await GetClientAsync();
                var acknowledged = await client.Upsert(rec);
                if (acknowledged is null || acknowledged.Id is null ||
                    acknowledged.Id.ToString() != rec.Id.ToString() ||
                    Des<Holon>(acknowledged.DataJson)?.Id != id)
                    throw new InvalidDataException("SurrealDB upsert did not acknowledge the staged holon identity.");
                // Typed CQL content fields beside the opaque DataJson. A record without the version marker is
                // refused for content queries, so a failed second write can never produce a wrong answer.
                await client.RawQuery("UPDATE $record SET cql_name = $name, cql_description = $description, cql_deleted = $deleted, cql_meta = $meta, cql_content_version = $version",
                    new Dictionary<string, object?> { ["record"] = rec.Id, ["name"] = holon.Name, ["description"] = holon.Description, ["deleted"] = holon.IsDeleted,
                        ["meta"] = SurrealDbCqlCompiler.MetadataFields(rec.DataJson),
                        ["version"] = SurrealDbCqlCompiler.ContentVersion });

                holon.Id = id;
                holon.ProviderUniqueStorageKey ??= new Dictionary<Core.Enums.ProviderType, string>();
                holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.SurrealDBOASIS] = id.ToString("D");
                var savedCount = 1;
                if (saveChildren && holon.Children != null)
                {
                    foreach (var child in holon.Children)
                    {
                        if (child == null) continue;
                        child.ParentHolonId = id;
                        var childResult = await SaveHolonAsync(child, recursive, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider);
                        if (childResult.IsError || !childResult.IsSaved)
                            throw new InvalidDataException($"Child holon {child.Id} was not saved: {childResult.Message}");
                        savedCount += childResult.SavedCount;
                    }
                }
                result.Result = holon;
                result.IsSaved = true;
                result.SavedCount = savedCount;
                // HolonManager owns clean-state and revision publication.

            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var saved = new List<IHolon>(); var errors = new List<string>(); var savedTotal = 0;
            foreach (var h in holons)
            {
                var r = await SaveHolonAsync(h, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider);
                if (r.IsError)
                {
                    errors.Add(r.Message ?? "Native holon save failed.");
                    if (!continueOnError) break;
                }
                else if (r.IsSaved && r.Result != null) { saved.Add(r.Result); savedTotal += r.SavedCount; }
            }
            result.Result = saved;
            result.IsError = errors.Count > 0;
            result.ErrorCount = errors.Count;
            result.IsSaved = saved.Count > 0;
            result.SavedCount = savedTotal;
            result.Message = errors.Count > 0 ? string.Join("; ", errors) : $"SurrealDBOASIS: {saved.Count} holon(s) saved.";

            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;

        // ─── Holon loading ────────────────────────────────────────────────────────

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                await using var client = await GetClientAsync();
                var rec = await client.Select<HolonRecord>(RecordId.From("oasis_holons", id.ToString("D")));
                if (rec == null || rec.IsDeleted) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: No holon for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return result; }
                var holon = Des<Holon>(rec.DataJson); if (holon == null) { OASISErrorHandling.HandleError(ref result, "SurrealDBOASIS: Deserialise failed."); return result; }
                result.Result = holon; result.IsError = false; result.IsLoaded = true; result.LoadedCount = 1; result.Message = "SurrealDBOASIS: loaded.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string pk, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (Guid.TryParse(pk, out Guid id)) return await LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, $"SurrealDBOASIS: Invalid GUID '{pk}'."); return r; }

        public override OASISResult<IHolon> LoadHolon(string pk, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonAsync(pk, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                await using var client = await GetClientAsync();
                var all = await client.Select<HolonRecord>("oasis_holons");
                var holons = all.Where(r => !r.IsDeleted && (type == HolonType.All || r.HolonType == (int)type)).Select(r => Des<Holon>(r.DataJson)).Where(h => h != null).Cast<IHolon>().ToList();
                result.Result = holons; result.IsError = false; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"SurrealDBOASIS: Loaded {holons.Count} holon(s).";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                await using var client = await GetClientAsync();
                var all = await client.Select<HolonRecord>("oasis_holons");
                var parentStr = id.ToString();
                var holons = all.Where(r => !r.IsDeleted && r.ParentHolonId == parentStr && (type == HolonType.All || r.HolonType == (int)type)).Select(r => Des<Holon>(r.DataJson)).Where(h => h != null).Cast<IHolon>().ToList();
                result.Result = holons; result.IsError = false; result.IsLoaded = true; result.LoadedCount = holons.Count; result.Message = $"SurrealDBOASIS: Loaded {holons.Count} holon(s) for parent '{id}'.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string pk, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (Guid.TryParse(pk, out Guid id)) return await LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, $"SurrealDBOASIS: Invalid GUID '{pk}'."); return r; }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string pk, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsForParentAsync(pk, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        // ─── Holon deletion ───────────────────────────────────────────────────────

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var (deleted, holon) = await DeleteNativeHolonAsync(id, true);
                if (deleted.IsError || !deleted.IsDeleted) { OASISErrorHandling.HandleError(ref result, deleted.Message); result.ErrorCode = deleted.ErrorCode; return result; }
                result.Result = holon; result.IsError = false; result.IsDeleted = true; result.DeletedCount = 1; result.Message = $"SurrealDBOASIS: Holon '{id}' soft-deleted.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return result;
        }

        public override OASISResult<IHolon> DeleteHolon(Guid id) => DeleteHolonAsync(id).Result;

        /// <summary>Soft delete (tombstone) or hard delete of one native holon record.</summary>
        public async Task<OASISResult<bool>> DeleteHolonSoftAsync(Guid id, bool softDelete = true) => (await DeleteNativeHolonAsync(id, softDelete)).Result;

        private async Task<(OASISResult<bool> Result, IHolon? Holon)> DeleteNativeHolonAsync(Guid id, bool softDelete)
        {
            var result = new OASISResult<bool>();
            Holon? holon = null;
            try
            {
                await using var client = await GetClientAsync();
                var recordId = RecordId.From("oasis_holons", id.ToString("D"));
                var rec = await client.Select<HolonRecord>(recordId);
                if (rec == null || (softDelete && rec.IsDeleted)) { OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: No holon for ID '{id}'."); result.ErrorCode = OASISResultErrorCodes.RecordNotFound; return (result, null); }
                holon = Des<Holon>(rec.DataJson) ?? throw new InvalidDataException($"Stored holon '{id}' could not be read.");
                if (softDelete)
                {
                    holon.DeletedDate = DateTime.UtcNow; NextGenSoftware.OASIS.API.Core.Holons.OChain.OChainStamper.StampDeletion(holon);
                    var saved = await SaveHolonAsync(holon, saveChildren: false);
                    if (saved.IsError || !saved.IsSaved) { OASISErrorHandling.HandleError(ref result, saved.Message); return (result, null); }
                }
                else
                {
                    await client.Delete(recordId);
                    if (await client.Select<HolonRecord>(recordId) != null) throw new InvalidDataException($"SurrealDB still holds holon '{id}' after delete.");
                }
                result.Result = true; result.IsDeleted = true; result.DeletedCount = 1;
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, $"SurrealDBOASIS: {ex.Message}"); }
            return (result, holon);
        }

        public OASISResult<bool> DeleteHolonSoft(Guid id, bool softDelete = true) => DeleteHolonSoftAsync(id, softDelete).Result;
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string pk) { if (Guid.TryParse(pk, out Guid id)) return await DeleteHolonAsync(id); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, $"SurrealDBOASIS: Invalid GUID '{pk}'."); return r; }
        public override OASISResult<IHolon> DeleteHolon(string pk) => DeleteHolonAsync(pk).Result;

        // ─── Search + Metadata ────────────────────────────────────────────────────

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        {
            var result = new OASISResult<ISearchResults>();
            try { string? q = searchParams.SearchGroups?.OfType<SearchTextGroup>().FirstOrDefault()?.SearchQuery?.ToLower(); var all = await LoadAllHolonsAsync(); var holons = all.Result?.ToList() ?? new List<IHolon>(); if (!string.IsNullOrEmpty(q)) holons = holons.Where(h => h.Name?.ToLower().Contains(q) == true || h.Description?.ToLower().Contains(q) == true).ToList(); result.Result = new SearchResults { SearchResultHolons = holons, NumberOfResults = holons.Count }; result.IsError = false; result.Message = $"SurrealDBOASIS: Found {holons.Count} result(s)."; }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }

        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0) => SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { var all = await LoadAllHolonsAsync(type); var holons = all.Result?.Where(h => h.MetaData != null && h.MetaData.TryGetValue(metaKey, out var v) && v?.ToString() == metaValue).ToList() ?? new List<IHolon>(); if (all.IsError) { var failed = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref failed, all.Message); return failed; } return new OASISResult<IEnumerable<IHolon>> { Result = holons, IsError = false, IsLoaded = true, LoadedCount = holons.Count, Message = $"SurrealDBOASIS: {holons.Count} holon(s)." }; }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> metaKvp, MetaKeyValuePairMatchMode mode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { var all = await LoadAllHolonsAsync(type); bool IsMatch(IHolon h) { if (h.MetaData == null) return false; var checks = metaKvp.Select(kvp => h.MetaData.TryGetValue(kvp.Key, out var v) && v?.ToString() == kvp.Value); return mode == MetaKeyValuePairMatchMode.Any ? checks.Any(c => c) : checks.All(c => c); } var holons = all.Result?.Where(IsMatch).ToList() ?? new List<IHolon>(); if (all.IsError) { var failed = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref failed, all.Message); return failed; } return new OASISResult<IEnumerable<IHolon>> { Result = holons, IsError = false, IsLoaded = true, LoadedCount = holons.Count, Message = $"SurrealDBOASIS: {holons.Count} holon(s)." }; }

        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKvp, MetaKeyValuePairMatchMode mode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsByMetaDataAsync(metaKvp, mode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        // ─── Import / Export ──────────────────────────────────────────────────────

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons) { var s = await SaveHolonsAsync(holons, saveChildren: false, continueOnError: false); var ok = !s.IsError && s.IsSaved; return new OASISResult<bool> { Result = ok, IsError = !ok, IsSaved = ok, SavedCount = s.SavedCount, Message = s.Message }; }
        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => ImportAsync(holons).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0) => await LoadAllHolonsAsync();
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0) => ExportAllAsync(version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0) { var all = await LoadAllHolonsAsync(); var h = all.Result?.Where(x => x.CreatedByAvatarId == avatarId).ToList() ?? new List<IHolon>(); if (all.IsError) { var failed = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref failed, all.Message); return failed; } return new OASISResult<IEnumerable<IHolon>> { Result = h, IsError = false, IsLoaded = true, LoadedCount = h.Count, Message = $"SurrealDBOASIS: {h.Count} holon(s)." }; }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => ExportAllDataForAvatarByIdAsync(avatarId, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string u, int version = 0) { var a = await LoadAvatarByUsernameAsync(u); if (a.IsError || a.Result == null) { var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Not found."); return r; } return await ExportAllDataForAvatarByIdAsync(a.Result.Id, version); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string u, int version = 0) => ExportAllDataForAvatarByUsernameAsync(u, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string e, int version = 0) { var a = await LoadAvatarByEmailAsync(e); if (a.IsError || a.Result == null) { var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Not found."); return r; } return await ExportAllDataForAvatarByIdAsync(a.Result.Id, version); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string e, int version = 0) => ExportAllDataForAvatarByEmailAsync(e, version).Result;

        public bool IsVersionControlEnabled { get; set; } = false;
    }
}

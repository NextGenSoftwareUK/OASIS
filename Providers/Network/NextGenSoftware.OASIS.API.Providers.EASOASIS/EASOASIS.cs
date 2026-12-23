using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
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
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;

namespace NextGenSoftware.OASIS.API.Providers.EASOASIS
{
    /// <summary>
    /// EAS OASIS provider. Ethereum Attestation Service for on/off-chain attestations.
    /// Endpoint: https://easscan.org/graphql
    /// </summary>
    public partial class EASOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISNETProvider
    {
        private static OASISResult<T> NoRecordStore<T>()
            => new OASISResult<T> { IsError = true, ErrorCount = 1, ErrorCode = "EASOASIS_NO_RECORD_STORE",
                Message = "EASOASIS has no OASIS record store: it does not persist avatars or holons. The previous implementation echoed "
                    + "writes back and returned blank records for any id without touching the network." };

        private readonly HttpClient _http;
        private readonly string _rpcUrl;
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }

        private static readonly JsonSerializerOptions _jsonOpts = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private static string Ser(object obj) => JsonSerializer.Serialize(obj, _jsonOpts);
        private StringContent Json(object obj) => new StringContent(Ser(obj), Encoding.UTF8, "application/json");

        public EASOASIS(string rpcUrl = "https://easscan.org/graphql")
        {
            _rpcUrl = rpcUrl?.TrimEnd('/') ?? "https://easscan.org/graphql";
            _http = new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient { BaseAddress = new Uri(_rpcUrl + "/") };

            ProviderName = "EASOASIS";
            ProviderDescription = "EAS provider — Ethereum Attestation Service for on/off-chain attestations.";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.EASOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network);
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────

        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().GetAwaiter().GetResult();
        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.ActivateProviderAsync());
            var result = new OASISResult<bool>();
            try
            {
                if (_isActivated) { result.Result = true; result.Message = "EASOASIS already activated"; return result; }
                // EASScan is a GraphQL endpoint: a bare GET answers 400, so the health check is a minimal GraphQL query.
                var resp = await _http.PostAsync("", Json(new { query = "{ __typename }" }));
                if (!resp.IsSuccessStatusCode)
                {
                    OASISErrorHandling.HandleError(ref result, $"EASOASIS GraphQL health check failed ({resp.StatusCode})");
                    return result;
                }
                using (var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()))
                {
                    if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
                        !data.TryGetProperty("__typename", out var typeName) || typeName.GetString() != "Query")
                    {
                        OASISErrorHandling.HandleError(ref result, "EASOASIS GraphQL health check did not return the Query root type.");
                        return result;
                    }
                }
                _isActivated = true;
                result.Result = true;
                result.Message = "EASOASIS activated successfully";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"EASOASIS activation failed: {ex.Message}", ex);
            }
            return result;
        }

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.DeActivateProviderAsync());
            var result = new OASISResult<bool>();
            try
            {
                _isActivated = false;
                _http.Dispose();
                result.Result = true;
                result.Message = "EASOASIS deactivated";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"EASOASIS deactivation failed: {ex.Message}", ex);
            }
            return result;
        }

        // ── Avatar CRUD ───────────────────────────────────────────────────────

        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0) => _evm != null ? _evm.LoadAvatarAsync(id, version) : Task.FromResult(NoRecordStore<IAvatar>());

        public override Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar) => _evm != null ? _evm.SaveAvatarAsync(avatar) : Task.FromResult(NoRecordStore<IAvatar>());

        public override Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true) => _evm != null ? _evm.DeleteAvatarAsync(id, softDelete) : Task.FromResult(NoRecordStore<bool>());

        public override Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0) => _evm != null ? _evm.LoadAllAvatarsAsync(version) : Task.FromResult(NoRecordStore<IEnumerable<IAvatar>>());

        // ── Holon CRUD ────────────────────────────────────────────────────────

        public override Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IHolon>());

        public override Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => _evm != null ? _evm.SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider) : Task.FromResult(NoRecordStore<IHolon>());

        public override Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadAllHolonsAsync(holonType, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());

        public override Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => _evm != null ? _evm.SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());

        // ── Search ────────────────────────────────────────────────────────────

        public override Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0) => _evm != null ? _evm.SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version) : Task.FromResult(NoRecordStore<ISearchResults>());

        // ── Avatar Detail ─────────────────────────────────────────────────────

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0) => _evm != null ? _evm.LoadAvatarDetailAsync(id, version) : Task.FromResult(NoRecordStore<IAvatarDetail>());

        public override Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatarDetail) => _evm != null ? _evm.SaveAvatarDetailAsync(avatarDetail) : Task.FromResult(NoRecordStore<IAvatarDetail>());

        public override Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0) => _evm != null ? _evm.LoadAllAvatarDetailsAsync(version) : Task.FromResult(NoRecordStore<IEnumerable<IAvatarDetail>>());

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0) => _evm != null ? _evm.ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());

        // ── IOASISNETProvider ─────────────────────────────────────────────────

        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long lat, long lon, int radius)
        { if (_evm != null) return _evm.GetAvatarsNearMe(lat, lon, radius);
            // No OASIS record store: an empty success would claim nothing is nearby.
            return NoRecordStore<IEnumerable<IAvatar>>();
        }

        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long lat, long lon, int radius, HolonType holonType = HolonType.All)
        { if (_evm != null) return _evm.GetHolonsNearMe(lat, lon, radius, holonType);
            // No OASIS record store: an empty success would claim nothing is nearby.
            return NoRecordStore<IEnumerable<IHolon>>();
        }

        // ── Sync wrappers ─────────────────────────────────────────────────────

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;
        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => LoadAvatarByProviderKeyAsync(providerKey, version).Result;
        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0) => LoadAvatarByUsernameAsync(avatarUsername, version).Result;
        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;
        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0) => LoadAvatarDetailByEmailAsync(avatarEmail, version).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0) => LoadAvatarDetailByUsernameAsync(avatarUsername, version).Result;
        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;
        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;
        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail) => SaveAvatarDetailAsync(avatarDetail).Result;
        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;
        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) => DeleteAvatarAsync(providerKey, softDelete).Result;
        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true) => DeleteAvatarByEmailAsync(avatarEmail, softDelete).Result;
        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true) => DeleteAvatarByUsernameAsync(avatarUsername, softDelete).Result;
        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0) => SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;
        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, version, continueOnError, loadChildrenFromProvider).Result;
        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;
        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;
        public override OASISResult<IHolon> DeleteHolon(Guid id) => _evm != null ? _evm.DeleteHolon(id) : NoRecordStore<IHolon>();
        public override OASISResult<IHolon> DeleteHolon(string providerKey) => _evm != null ? _evm.DeleteHolon(providerKey) : NoRecordStore<IHolon>();
        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => ImportAsync(holons).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => ExportAllDataForAvatarByIdAsync(avatarId, version).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0) => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0) => ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0) => ExportAllAsync(version).Result;

        // ── Missing async stubs ───────────────────────────────────────────────

        public override Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0) => _evm != null ? _evm.LoadAvatarByProviderKeyAsync(providerKey, version) : Task.FromResult(NoRecordStore<IAvatar>());
        public override Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0) => _evm != null ? _evm.LoadAvatarByUsernameAsync(avatarUsername, version) : Task.FromResult(NoRecordStore<IAvatar>());
        public override Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0) => _evm != null ? _evm.LoadAvatarByEmailAsync(avatarEmail, version) : Task.FromResult(NoRecordStore<IAvatar>());
        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0) => _evm != null ? _evm.LoadAvatarDetailByEmailAsync(avatarEmail, version) : Task.FromResult(NoRecordStore<IAvatarDetail>());
        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0) => _evm != null ? _evm.LoadAvatarDetailByUsernameAsync(avatarUsername, version) : Task.FromResult(NoRecordStore<IAvatarDetail>());
        public override Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true) => _evm != null ? _evm.DeleteAvatarAsync(providerKey, softDelete) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true) => _evm != null ? _evm.DeleteAvatarByEmailAsync(avatarEmail, softDelete) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true) => _evm != null ? _evm.DeleteAvatarByUsernameAsync(avatarUsername, softDelete) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id) => _evm != null ? _evm.DeleteHolonAsync(id) : Task.FromResult(NoRecordStore<IHolon>());
        public override Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey) => _evm != null ? _evm.DeleteHolonAsync(providerKey) : Task.FromResult(NoRecordStore<IHolon>());
        public override Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IHolon>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons) => _evm != null ? _evm.ImportAsync(holons) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0) => _evm != null ? _evm.ExportAllDataForAvatarByIdAsync(avatarId, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0) => _evm != null ? _evm.ExportAllDataForAvatarByUsernameAsync(avatarUsername, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0) => _evm != null ? _evm.ExportAllAsync(version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
    }
}

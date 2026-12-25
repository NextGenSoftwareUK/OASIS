using System;
using System.Collections.Generic;
using System.Net.Http;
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
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;

namespace NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS
{
    /// <summary>
    /// Polygon ID (Privado ID) OASIS Provider: issuer-node credential schemas and claims, plus iden3 Baby Jubjub identity keys.
    /// Docs: https://docs.privado.id/docs/issuer-node/issuer-node-api/claim/apis
    /// </summary>
    public partial class PolygonIDOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISNETProvider, IOASISBlockchainStorageProvider
    {
        private static OASISResult<T> NoRecordStore<T>()
            => new OASISResult<T> { IsError = true, ErrorCount = 1, ErrorCode = "POLYGONIDOASIS_NO_RECORD_STORE",
                Message = "PolygonIDOASIS has no OASIS record store: it does not persist avatars or holons. The previous implementation echoed "
                    + "writes back and returned blank records for any id without touching the network." };

        private readonly HttpClient _http;
        private readonly string _apiUrl;
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }

        private static readonly JsonSerializerOptions _jsonOpts = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private static string Ser(object obj) => JsonSerializer.Serialize(obj, _jsonOpts);
        private StringContent Json(object obj) => new StringContent(Ser(obj), Encoding.UTF8, "application/json");

        public PolygonIDOASIS(string apiUrl = "")
        {
            _apiUrl = apiUrl?.TrimEnd('/') ?? "";
            _http = _apiUrl.Length == 0 ? new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient() : new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient { BaseAddress = new Uri(_apiUrl + "/") };

            ProviderName = "PolygonIDOASIS";
            ProviderDescription = "Polygon ID (Privado ID) issuer-node verifiable credentials and Baby Jubjub identity keys";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.PolygonIDOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Identity);
        }

        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().GetAwaiter().GetResult();
        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.ActivateProviderAsync());
            var result = new OASISResult<bool>();
            try
            {
                if (_isActivated) { result.Result = true; result.Message = "PolygonIDOASIS already activated"; return result; }
                _isActivated = true;
                result.Result = true;
                result.Message = "PolygonIDOASIS activated successfully";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"PolygonIDOASIS activation failed: {ex.Message}", ex); }
            return result;
        }

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.DeActivateProviderAsync());
            var result = new OASISResult<bool>();
            try { _isActivated = false; _http.Dispose(); result.Result = true; result.Message = "PolygonIDOASIS deactivated"; }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"PolygonIDOASIS deactivation failed: {ex.Message}", ex); }
            return result;
        }

        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0) => _evm != null ? _evm.LoadAvatarAsync(id, version) : Task.FromResult(NoRecordStore<IAvatar>());
        public override Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0) => _evm != null ? _evm.LoadAvatarByUsernameAsync(avatarUsername, version) : Task.FromResult(NoRecordStore<IAvatar>());
        public override Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar) => _evm != null ? _evm.SaveAvatarAsync(avatar) : Task.FromResult(NoRecordStore<IAvatar>());
        public override Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true) => _evm != null ? _evm.DeleteAvatarAsync(id, softDelete) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0) => _evm != null ? _evm.LoadAllAvatarsAsync(version) : Task.FromResult(NoRecordStore<IEnumerable<IAvatar>>());
        public override Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IHolon>());
        public override Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => _evm != null ? _evm.SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider) : Task.FromResult(NoRecordStore<IHolon>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType holonType = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadAllHolonsAsync(holonType, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => _evm != null ? _evm.SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0) => _evm != null ? _evm.SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version) : Task.FromResult(NoRecordStore<ISearchResults>());
        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0) => _evm != null ? _evm.LoadAvatarDetailAsync(id, version) : Task.FromResult(NoRecordStore<IAvatarDetail>());
        public override Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatarDetail) => _evm != null ? _evm.SaveAvatarDetailAsync(avatarDetail) : Task.FromResult(NoRecordStore<IAvatarDetail>());
        public override Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0) => _evm != null ? _evm.LoadAllAvatarDetailsAsync(version) : Task.FromResult(NoRecordStore<IEnumerable<IAvatarDetail>>());
        public override Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0) => _evm != null ? _evm.LoadAvatarByProviderKeyAsync(providerKey, version) : Task.FromResult(NoRecordStore<IAvatar>());
        public override Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0) => _evm != null ? _evm.LoadAvatarByEmailAsync(avatarEmail, version) : Task.FromResult(NoRecordStore<IAvatar>());
        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0) => _evm != null ? _evm.LoadAvatarDetailByEmailAsync(avatarEmail, version) : Task.FromResult(NoRecordStore<IAvatarDetail>());
        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0) => _evm != null ? _evm.LoadAvatarDetailByUsernameAsync(avatarUsername, version) : Task.FromResult(NoRecordStore<IAvatarDetail>());
        public override Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true) => _evm != null ? _evm.DeleteAvatarAsync(providerKey, softDelete) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true) => _evm != null ? _evm.DeleteAvatarByEmailAsync(avatarEmail, softDelete) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true) => _evm != null ? _evm.DeleteAvatarByUsernameAsync(avatarUsername, softDelete) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IHolon>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => _evm != null ? _evm.LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id) => _evm != null ? _evm.DeleteHolonAsync(id) : Task.FromResult(NoRecordStore<IHolon>());
        public override Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey) => _evm != null ? _evm.DeleteHolonAsync(providerKey) : Task.FromResult(NoRecordStore<IHolon>());
        public override Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons) => _evm != null ? _evm.ImportAsync(holons) : Task.FromResult(NoRecordStore<bool>());
        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0) => _evm != null ? _evm.ExportAllDataForAvatarByIdAsync(avatarId, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0) => _evm != null ? _evm.ExportAllDataForAvatarByUsernameAsync(avatarUsername, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0) => _evm != null ? _evm.ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());
        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0) => _evm != null ? _evm.ExportAllAsync(version) : Task.FromResult(NoRecordStore<IEnumerable<IHolon>>());

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;
        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => LoadAvatarByProviderKeyAsync(providerKey, version).Result;
        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0) => LoadAvatarByUsernameAsync(avatarUsername, version).Result;
        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;
        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;
        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;
        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;
        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) => DeleteAvatarAsync(providerKey, softDelete).Result;
        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true) => DeleteAvatarByEmailAsync(avatarEmail, softDelete).Result;
        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true) => DeleteAvatarByUsernameAsync(avatarUsername, softDelete).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0) => LoadAvatarDetailByEmailAsync(avatarEmail, version).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0) => LoadAvatarDetailByUsernameAsync(avatarUsername, version).Result;
        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;
        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail) => SaveAvatarDetailAsync(avatarDetail).Result;
        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0) => SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;
        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0) => LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;
        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false) => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;
        public override OASISResult<IHolon> DeleteHolon(Guid id) => _evm != null ? _evm.DeleteHolon(id) : NoRecordStore<IHolon>();
        public override OASISResult<IHolon> DeleteHolon(string providerKey) => _evm != null ? _evm.DeleteHolon(providerKey) : NoRecordStore<IHolon>();
        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => ImportAsync(holons).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => ExportAllDataForAvatarByIdAsync(avatarId, version).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0) => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0) => ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0) => ExportAllAsync(version).Result;

        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
            => _evm != null ? _evm.GetAvatarsNearMe(geoLat, geoLong, radiusInMeters) : NoRecordStore<IEnumerable<IAvatar>>();
        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, HolonType Type)
            => _evm != null ? _evm.GetHolonsNearMe(geoLat, geoLong, radiusInMeters, Type) : NoRecordStore<IEnumerable<IHolon>>();

        public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) { var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request) { var r = new OASISResult<double>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request) { var r = new OASISResult<double>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request) { var r = new OASISResult<IList<IWalletTransaction>>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request) { var r = new OASISResult<IList<IWalletTransaction>>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        /// <summary>New iden3 Baby Jubjub key pair (the key type of a Polygon ID identity). PrivateKey is 32 bytes hex;
        /// PublicKey is the iden3 compressed point (hex) and WalletAddressLegacy the uncompressed "x,y" decimal pair.</summary>
        public OASISResult<IKeyPairAndWallet> GenerateKeyPair()
        {
            var r = new OASISResult<IKeyPairAndWallet>();
            try
            {
                byte[] prv = BabyJubJub.NewPrivateKey();
                var pub = BabyJubJub.PublicKey(prv);
                r.Result = new KeyHelper.KeyPairAndWallet
                {
                    PrivateKey = Convert.ToHexString(prv).ToLowerInvariant(),
                    PublicKey = Convert.ToHexString(BabyJubJub.Compress(pub)).ToLowerInvariant(),
                    WalletAddressLegacy = pub.X + "," + pub.Y
                };
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error generating Baby Jubjub key pair: {ex.Message}", ex); }
            return r;
        }
        public Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync() => Task.FromResult(GenerateKeyPair());
        /// <summary>A new Polygon account with a BIP-39 seed phrase; PublicKey is the address.</summary>
        public Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(System.Threading.CancellationToken token = default)
        {
            var words = new NBitcoin.Mnemonic(NBitcoin.Wordlist.English, NBitcoin.WordCount.Twelve).ToString();
            var account = new Nethereum.HdWallet.Wallet(words, null).GetAccount(0);
            return Task.FromResult(new OASISResult<(string, string, string)> { Result = (account.Address, account.PrivateKey, words) });
        }
        /// <summary>Restores the account at m/44'/60'/0'/0/0 from a BIP-39 seed phrase; PublicKey is the address.</summary>
        public Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, System.Threading.CancellationToken token = default)
        {
            var result = new OASISResult<(string, string)>();
            try
            {
                var account = new Nethereum.HdWallet.Wallet(seedPhrase.Trim(), null).GetAccount(0);
                result.Result = (account.Address, account.PrivateKey);
            }
            catch (System.Exception ex) { OASISErrorHandling.HandleError(ref result, $"PolygonIDOASIS could not restore the account: {ex.Message}", ex); }
            return Task.FromResult(result);
        }
        public async Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey) { var r = new OASISResult<BridgeTransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress) { var r = new OASISResult<BridgeTransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, System.Threading.CancellationToken token = default) { var r = new OASISResult<BridgeTransactionStatus>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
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

namespace NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS
{
    /// <summary>
    /// OASIS provider for ZKsync SSO — passkey-based smart accounts on ZKsync Era.
    /// Uses the ZKsync Era JSON-RPC (https://mainnet.era.zksync.io/) and the block explorer API.
    /// Write operations require a passkey-signed transaction built with the ZKsync SSO SDK.
    /// </summary>
    public partial class ZkSyncSSOOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISNETProvider
    {
        private readonly HttpClient _rpcHttp;
        private readonly HttpClient _explorerHttp;
        private readonly string _rpcUrl;
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }

        public ZkSyncSSOOASIS(string rpcUrl = "https://mainnet.era.zksync.io/")
        {
            _rpcUrl = rpcUrl;
            _rpcHttp = new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient();
            _rpcHttp.DefaultRequestHeaders.Add("Accept", "application/json");
            _explorerHttp = new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient { BaseAddress = new Uri("https://block-explorer-api.mainnet.zksync.io") };
            _explorerHttp.DefaultRequestHeaders.Add("Accept", "application/json");

            ProviderName = "ZkSyncSSOOASIS";
            ProviderDescription = "ZKsync SSO provider — passkey smart accounts on ZKsync Era";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.ZkSyncSSOOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network));
        }

        private async Task<JsonElement> RpcAsync(string method, object[] rpcParams)
        {
            var payload = new { jsonrpc = "2.0", id = 1, method, @params = rpcParams };
            var response = await _rpcHttp.PostAsJsonAsync(_rpcUrl, payload);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (body.TryGetProperty("error", out var err)) throw new Exception(err.GetRawText());
            return body.TryGetProperty("result", out var r) ? r : body;
        }

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.ActivateProviderAsync());
            var result = new OASISResult<bool>();
            try
            {
                await RpcAsync("eth_chainId", Array.Empty<object>());
                _isActivated = true; result.Result = true; result.Message = "ZkSyncSSOOASIS activated.";
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().Result;
        public override async Task<OASISResult<bool>> DeActivateProviderAsync() { if (_evm != null) return await EvmLifecycleAsync(_evm.DeActivateProviderAsync()); _isActivated = false; return await Task.FromResult(new OASISResult<bool>(true)); }
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().Result;

        // ─── Avatars ──────────────────────────────────────────────────────────────

        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarByProviderKeyAsync(providerKey, version);
            // providerKey = EVM address on ZKsync Era
            var result = new OASISResult<IAvatar>();
            try
            {
                var balanceHex = await RpcAsync("eth_getBalance", new object[] { providerKey, "latest" });
                var txCountHex = await RpcAsync("eth_getTransactionCount", new object[] { providerKey, "latest" });

                var avatar = new Avatar();
                avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.ZkSyncSSOOASIS] = providerKey;
                avatar.Username = providerKey;

                var balStr = balanceHex.GetString() ?? "0x0";
                avatar.MetaData["zksync_balance_hex"] = balStr;
                if (txCountHex.ValueKind == JsonValueKind.String)
                {
                    var txCountStr = txCountHex.GetString() ?? "0x0";
                    if (txCountStr.StartsWith("0x") && int.TryParse(txCountStr[2..], System.Globalization.NumberStyles.HexNumber, null, out var txCount))
                        avatar.MetaData["zksync_tx_count"] = txCount.ToString();
                }
                result.Result = avatar;
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => LoadAvatarByProviderKeyAsync(providerKey, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0)
            => _evm != null ? await _evm.LoadAvatarByUsernameAsync(avatarUsername, version) : await LoadAvatarByProviderKeyAsync(avatarUsername, version);
        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0) => LoadAvatarByUsernameAsync(avatarUsername, version).Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarAsync(id, version); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Use LoadAvatarByProviderKey(address)."); return await Task.FromResult(r); }
        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;
        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarByEmailAsync(avatarEmail, version); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Use LoadAvatarByProviderKey(address)."); return await Task.FromResult(r); }
        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;
        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        { if (_evm != null) return await _evm.LoadAllAvatarsAsync(version); var r = new OASISResult<IEnumerable<IAvatar>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: LoadAllAvatars not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarDetailAsync(id, version); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarDetailByEmailAsync(avatarEmail, version); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0) => LoadAvatarDetailByEmailAsync(avatarEmail, version).Result;
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarDetailByUsernameAsync(avatarUsername, version); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0) => LoadAvatarDetailByUsernameAsync(avatarUsername, version).Result;
        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        { if (_evm != null) return await _evm.LoadAllAvatarDetailsAsync(version); var r = new OASISResult<IEnumerable<IAvatarDetail>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;
        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
        { if (_evm != null) return await _evm.SaveAvatarAsync(avatar); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Read-only provider."); return await Task.FromResult(r); }
        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;
        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatar)
        { if (_evm != null) return await _evm.SaveAvatarDetailAsync(avatar); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatar) => SaveAvatarDetailAsync(avatar).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        { if (_evm != null) return await _evm.DeleteAvatarAsync(id, softDelete); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true)
        { if (_evm != null) return await _evm.DeleteAvatarAsync(providerKey, softDelete); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) => DeleteAvatarAsync(providerKey, softDelete).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true)
        { if (_evm != null) return await _evm.DeleteAvatarByEmailAsync(avatarEmail, softDelete); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true) => DeleteAvatarByEmailAsync(avatarEmail, softDelete).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true)
        { if (_evm != null) return await _evm.DeleteAvatarByUsernameAsync(avatarUsername, softDelete); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true) => DeleteAvatarByUsernameAsync(avatarUsername, softDelete).Result;

        // ─── Holons (transactions) ────────────────────────────────────────────────

        private static IHolon TxToHolon(JsonElement tx)
        {
            var holon = new Holon();
            if (tx.TryGetProperty("hash", out var h)) { holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.ZkSyncSSOOASIS] = h.GetString() ?? ""; holon.Name = h.GetString(); }
            if (tx.TryGetProperty("from", out var f)) holon.MetaData["zksync_from"] = f.GetString() ?? "";
            if (tx.TryGetProperty("to", out var t) && t.ValueKind != JsonValueKind.Null) holon.MetaData["zksync_to"] = t.GetString() ?? "";
            if (tx.TryGetProperty("value", out var v)) holon.MetaData["zksync_value"] = v.GetString() ?? "";
            if (tx.TryGetProperty("blockNumber", out var bn)) holon.MetaData["zksync_block"] = bn.GetString() ?? "";
            return holon;
        }

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version);
            var result = new OASISResult<IHolon>();
            try
            {
                var tx = await RpcAsync("eth_getTransactionByHash", new object[] { providerKey });
                result.Result = TxToHolon(tx);
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Use LoadHolonAsync(txHash)."); return await Task.FromResult(r); }
        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
            // Uses ZKsync Era block explorer API for tx list
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var response = await _explorerHttp.GetAsync($"/api?module=account&action=txlist&address={providerKey}&sort=desc");
                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadFromJsonAsync<JsonElement>();
                    var holons = new List<IHolon>();
                    if (body.TryGetProperty("result", out var results) && results.ValueKind == JsonValueKind.Array)
                        foreach (var tx in results.EnumerateArray()) holons.Add(TxToHolon(tx));
                    result.Result = holons;
                }
                else OASISErrorHandling.HandleError(ref result, $"ZkSyncSSOOASIS: Tx list for '{providerKey}' failed ({response.StatusCode}).");
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Use LoadHolonsForParentAsync(address)."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: LoadAllHolons not supported — provide an address."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        { if (_evm != null) return await _evm.SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Write operations require a passkey-signed transaction built with the ZKsync SSO SDK."); return await Task.FromResult(r); }
        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        { if (_evm != null) return await _evm.SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Read-only provider."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id)
        { if (_evm != null) return await _evm.DeleteHolonAsync(id); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Read-only provider — on-chain transactions are immutable."); return await Task.FromResult(r); }
        public override OASISResult<IHolon> DeleteHolon(Guid id) => DeleteHolonAsync(id).Result;
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey)
        { if (_evm != null) return await _evm.DeleteHolonAsync(providerKey); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Read-only provider."); return await Task.FromResult(r); }
        public override OASISResult<IHolon> DeleteHolon(string providerKey) => DeleteHolonAsync(providerKey).Result;

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        { if (_evm != null) return await _evm.SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version);
            var result = new OASISResult<ISearchResults>();
            try
            {
                var query = searchParams.SearchGroups?.OfType<SearchTextGroup>().FirstOrDefault()?.SearchQuery ?? "";
                // Search by treating query as an address and returning recent transactions
                var txResult = await LoadHolonsForParentAsync(query);
                var sr = new SearchResults();
                sr.SearchResultHolons = (txResult.Result ?? Enumerable.Empty<IHolon>())
                    .Where(h => h.Name != null && h.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                h.ProviderUniqueStorageKey.TryGetValue(Core.Enums.ProviderType.ZkSyncSSOOASIS, out var k) && (k?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();
                result.Result = sr;
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
            => SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: MetaData search not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: MetaData search not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        // ─── Import / Export ──────────────────────────────────────────────────────
        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        { if (_evm != null) return await _evm.ImportAsync(holons); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Import not supported."); return await Task.FromResult(r); }
        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => ImportAsync(holons).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
        { if (_evm != null) return await _evm.ExportAllDataForAvatarByIdAsync(avatarId, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Export not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => ExportAllDataForAvatarByIdAsync(avatarId, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
        { if (_evm != null) return await _evm.ExportAllDataForAvatarByUsernameAsync(avatarUsername, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Export not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0) => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0)
        { if (_evm != null) return await _evm.ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Export not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0) => ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0)
        { if (_evm != null) return await _evm.ExportAllAsync(version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Export not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0) => ExportAllAsync(version).Result;

        // ─── IOASISNETProvider ────────────────────────────────────────────────────
        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
        { if (_evm != null) return _evm.GetAvatarsNearMe(geoLat, geoLong, radiusInMeters); var r = new OASISResult<IEnumerable<IAvatar>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Geolocation not supported."); return r; }
        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, HolonType Type)
        { if (_evm != null) return _evm.GetHolonsNearMe(geoLat, geoLong, radiusInMeters, Type); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "ZkSyncSSOOASIS: Geolocation not supported."); return r; }
    }
}

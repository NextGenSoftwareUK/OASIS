using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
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
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.InfuraOASIS
{
    /// <summary>
    /// OASIS provider for Infura — Ethereum JSON-RPC + IPFS gateway.
    /// Wallet addresses → Avatars. IPFS-pinned holons → Holons.
    /// SaveHolonAsync pins JSON to IPFS; LoadHolonAsync(CID) retrieves it.
    /// </summary>
    public partial class InfuraOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISNETProvider
    {
        private readonly HttpClient _rpcClient;
        private readonly HttpClient _ipfsClient;
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }

        public InfuraOASIS(string projectId = "", string projectSecret = "")
        {
            var rpcBase = string.IsNullOrEmpty(projectId) ? "https://mainnet.infura.io/v3/demo" : $"https://mainnet.infura.io/v3/{projectId}";
            _rpcClient = new HttpClient { BaseAddress = new Uri(rpcBase) };
            _rpcClient.DefaultRequestHeaders.Add("Accept", "application/json");
            _ipfsClient = new HttpClient { BaseAddress = new Uri("https://ipfs.infura.io:5001") };
            if (!string.IsNullOrEmpty(projectId) && !string.IsNullOrEmpty(projectSecret))
            {
                var auth = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{projectId}:{projectSecret}"));
                _ipfsClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth);
            }
            ProviderName = "InfuraOASIS";
            ProviderDescription = "Infura Ethereum RPC and IPFS Gateway Provider";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.InfuraOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain));
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage));
        }

        private async Task<JsonElement?> JsonRpcAsync(string method, object[] @params)
        {
            var payload = new { jsonrpc = "2.0", id = 1, method, @params };
            var response = await _rpcClient.PostAsJsonAsync("", payload);
            if (!response.IsSuccessStatusCode) return null;
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            return body.TryGetProperty("result", out var r) ? r : (JsonElement?)null;
        }

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.ActivateProviderAsync());
            var result = new OASISResult<bool>();
            try
            {
                var blockNumber = await JsonRpcAsync("eth_blockNumber", Array.Empty<object>());
                if (blockNumber.HasValue) { _isActivated = true; result.Result = true; result.Message = $"InfuraOASIS activated. Block: {blockNumber.Value}."; }
                else OASISErrorHandling.HandleError(ref result, "InfuraOASIS: RPC health check failed.");
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().Result;
        public override async Task<OASISResult<bool>> DeActivateProviderAsync() { if (_evm != null) return await EvmLifecycleAsync(_evm.DeActivateProviderAsync()); _isActivated = false; return new OASISResult<bool>(true); }
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().Result;

        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string providerKey, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarByProviderKeyAsync(providerKey, version);
            var result = new OASISResult<IAvatar>();
            try
            {
                var balance = await JsonRpcAsync("eth_getBalance", new object[] { providerKey, "latest" });
                var txCount = await JsonRpcAsync("eth_getTransactionCount", new object[] { providerKey, "latest" });
                var avatar = new Avatar();
                avatar.Username = providerKey;
                avatar.MetaData["infura_address"] = providerKey;
                avatar.MetaData["infura_eth_balance_hex"] = balance.HasValue ? balance.Value.GetString() : "0x0";
                avatar.MetaData["infura_tx_count_hex"] = txCount.HasValue ? txCount.Value.GetString() : "0x0";
                result.Result = avatar;
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string providerKey, int version = 0) => LoadAvatarByProviderKeyAsync(providerKey, version).Result;

        public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        { if (_evm != null) return await _evm.SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider);
            var result = new OASISResult<IHolon>();
            try
            {
                var json = System.Text.Json.JsonSerializer.Serialize(new { id = holon.Id, name = holon.Name, description = holon.Description, holonType = holon.HolonType.ToString(), metaData = holon.MetaData });
                using var content = new MultipartFormDataContent();
                content.Add(new StringContent(json), "file", "holon.json");
                var response = await _ipfsClient.PostAsync("/api/v0/add", content);
                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadFromJsonAsync<JsonElement>();
                    var cid = body.TryGetProperty("Hash", out var h) ? h.GetString() : body.TryGetProperty("hash", out var h2) ? h2.GetString() : "";
                    holon.MetaData["infura_ipfs_cid"] = cid;
                    result.Result = holon;
                    result.Message = $"InfuraOASIS: Holon pinned to IPFS. CID: {cid}";
                }
                else OASISErrorHandling.HandleError(ref result, $"InfuraOASIS: IPFS add failed ({response.StatusCode}). Ensure project credentials are set.");
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
        { if (_evm != null) return await _evm.SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Use SaveHolonAsync per holon."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
            => SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version);
            var result = new OASISResult<IHolon>();
            try
            {
                var response = await _ipfsClient.PostAsync($"/api/v0/cat?arg={providerKey}", null);
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    var doc = JsonDocument.Parse(json);
                    var holon = new Holon();
                    holon.Name = doc.RootElement.TryGetProperty("name", out var n) ? n.GetString() : "";
                    holon.Description = doc.RootElement.TryGetProperty("description", out var d) ? d.GetString() : "";
                    holon.MetaData["infura_ipfs_cid"] = providerKey;
                    result.Result = holon;
                }
                else OASISErrorHandling.HandleError(ref result, $"InfuraOASIS: IPFS cat failed ({response.StatusCode}) for CID '{providerKey}'.");
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<IHolon> LoadHolon(string providerKey, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(providerKey, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version);
            var result = new OASISResult<IEnumerable<IHolon>>(); var holons = new List<IHolon>();
            try
            {
                var response = await _ipfsClient.PostAsync($"/api/v0/ls?arg={providerKey}", null);
                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadFromJsonAsync<JsonElement>();
                    if (body.TryGetProperty("Objects", out var objects))
                        foreach (var obj in objects.EnumerateArray())
                            if (obj.TryGetProperty("Links", out var links))
                                foreach (var link in links.EnumerateArray())
                                {
                                    var holon = new Holon();
                                    holon.Name = link.TryGetProperty("Name", out var n) ? n.GetString() : "";
                                    holon.MetaData["infura_ipfs_cid"] = link.TryGetProperty("Hash", out var h) ? h.GetString() : "";
                                    holons.Add(holon);
                                }
                    result.Result = holons;
                }
                else OASISErrorHandling.HandleError(ref result, $"InfuraOASIS: IPFS ls failed ({response.StatusCode}).");
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string providerKey, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(providerKey, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Use LoadHolonAsync(ipfsCID)."); return await Task.FromResult(r); }
        public override OASISResult<IHolon> LoadHolon(Guid id, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Use LoadHolonsForParentAsync(ipfsDirectoryCID)."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadAllHolonsAsync(type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Use LoadHolonsForParentAsync(string ipfsDirectoryCID)."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsForParentAsync(id, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: MetaData search not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string metaKey, string metaValue, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKey, metaValue, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
        { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: MetaData search not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> metaKeyValuePairs, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode, HolonType type = HolonType.All, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LoadHolonsByMetaDataAsync(metaKeyValuePairs, metaKeyValuePairMatchMode, type, loadChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, loadChildrenFromProvider, version).Result;
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id)
        { if (_evm != null) return await _evm.DeleteHolonAsync(id); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Use DeleteHolonAsync(ipfsCID) to unpin."); return await Task.FromResult(r); }
        public override OASISResult<IHolon> DeleteHolon(Guid id) => DeleteHolonAsync(id).Result;
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey)
        { if (_evm != null) return await _evm.DeleteHolonAsync(providerKey);
            var result = new OASISResult<IHolon>();
            try
            {
                var response = await _ipfsClient.PostAsync($"/api/v0/pin/rm?arg={providerKey}", null);
                if (response.IsSuccessStatusCode) { result.Result = new Holon(); result.Message = $"InfuraOASIS: CID {providerKey} unpinned."; }
                else OASISErrorHandling.HandleError(ref result, $"InfuraOASIS: Unpin failed ({response.StatusCode}).");
            }
            catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
            return result;
        }
        public override OASISResult<IHolon> DeleteHolon(string providerKey) => DeleteHolonAsync(providerKey).Result;
        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        { if (_evm != null) return await _evm.SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version); var r = new OASISResult<ISearchResults>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Use LoadHolonAsync(CID) or LoadHolonsForParentAsync(directoryCID)."); return await Task.FromResult(r); }
        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
            => SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;
        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarAsync(id, version); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Use LoadAvatarByProviderKey(walletAddress)."); return await Task.FromResult(r); }
        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0) => LoadAvatarAsync(id, version).Result;
        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarByUsernameAsync(avatarUsername, version); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Use LoadAvatarByProviderKey(walletAddress)."); r.ErrorCode = OASISResultErrorCodes.LookupNotSupported; return await Task.FromResult(r); }
        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0) => LoadAvatarByUsernameAsync(avatarUsername, version).Result;
        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarByEmailAsync(avatarEmail, version); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Email lookup not supported."); r.ErrorCode = OASISResultErrorCodes.LookupNotSupported; return await Task.FromResult(r); }
        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => LoadAvatarByEmailAsync(avatarEmail, version).Result;
        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int version = 0)
        { if (_evm != null) return await _evm.LoadAllAvatarsAsync(version); var r = new OASISResult<IEnumerable<IAvatar>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Enumeration not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int version = 0) => LoadAllAvatarsAsync(version).Result;
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarDetailAsync(id, version); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int version = 0) => LoadAvatarDetailAsync(id, version).Result;
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarDetailByEmailAsync(avatarEmail, version); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string avatarEmail, int version = 0) => LoadAvatarDetailByEmailAsync(avatarEmail, version).Result;
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0)
        { if (_evm != null) return await _evm.LoadAvatarDetailByUsernameAsync(avatarUsername, version); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string avatarUsername, int version = 0) => LoadAvatarDetailByUsernameAsync(avatarUsername, version).Result;
        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        { if (_evm != null) return await _evm.LoadAllAvatarDetailsAsync(version); var r = new OASISResult<IEnumerable<IAvatarDetail>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int version = 0) => LoadAllAvatarDetailsAsync(version).Result;
        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
        { if (_evm != null) return await _evm.SaveAvatarAsync(avatar); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: ETH accounts require a keypair."); return await Task.FromResult(r); }
        public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar) => SaveAvatarAsync(avatar).Result;
        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatar)
        { if (_evm != null) return await _evm.SaveAvatarDetailAsync(avatar); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatar) => SaveAvatarDetailAsync(avatar).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool softDelete = true)
        { if (_evm != null) return await _evm.DeleteAvatarAsync(id, softDelete); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: ETH accounts cannot be deleted."); return await Task.FromResult(r); }
        public override OASISResult<bool> DeleteAvatar(Guid id, bool softDelete = true) => DeleteAvatarAsync(id, softDelete).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(string providerKey, bool softDelete = true)
        { if (_evm != null) return await _evm.DeleteAvatarAsync(providerKey, softDelete); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: ETH accounts cannot be deleted."); return await Task.FromResult(r); }
        public override OASISResult<bool> DeleteAvatar(string providerKey, bool softDelete = true) => DeleteAvatarAsync(providerKey, softDelete).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string avatarEmail, bool softDelete = true)
        { if (_evm != null) return await _evm.DeleteAvatarByEmailAsync(avatarEmail, softDelete); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<bool> DeleteAvatarByEmail(string avatarEmail, bool softDelete = true) => DeleteAvatarByEmailAsync(avatarEmail, softDelete).Result;
        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string avatarUsername, bool softDelete = true)
        { if (_evm != null) return await _evm.DeleteAvatarByUsernameAsync(avatarUsername, softDelete); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Not supported."); return await Task.FromResult(r); }
        public override OASISResult<bool> DeleteAvatarByUsername(string avatarUsername, bool softDelete = true) => DeleteAvatarByUsernameAsync(avatarUsername, softDelete).Result;
        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        { if (_evm != null) return await _evm.ImportAsync(holons); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Import not supported."); return await Task.FromResult(r); }
        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => ImportAsync(holons).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
        { if (_evm != null) return await _evm.ExportAllDataForAvatarByIdAsync(avatarId, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Export not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => ExportAllDataForAvatarByIdAsync(avatarId, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
        { if (_evm != null) return await _evm.ExportAllDataForAvatarByUsernameAsync(avatarUsername, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Export not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0) => ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0)
        { if (_evm != null) return await _evm.ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Export not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0) => ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).Result;
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0)
        { if (_evm != null) return await _evm.ExportAllAsync(version); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Export not supported."); return await Task.FromResult(r); }
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0) => ExportAllAsync(version).Result;
        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
        { var r = new OASISResult<IEnumerable<IAvatar>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Geolocation not supported."); return r; }
        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, HolonType Type)
        { var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "InfuraOASIS: Geolocation not supported."); return r; }
    }
}

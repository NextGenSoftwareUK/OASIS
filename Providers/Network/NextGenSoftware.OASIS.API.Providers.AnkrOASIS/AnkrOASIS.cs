using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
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

namespace NextGenSoftware.OASIS.API.Providers.AnkrOASIS
{
    public partial class AnkrOASIS : OASISStorageProviderBase, IOASISStorageProvider
    {
        private readonly HttpClient _http;
        private readonly string[] _blockchains;
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }

        public AnkrOASIS(string apiKey = "", string[] blockchains = null)
        {
            _blockchains = blockchains ?? new[] { "eth", "bsc", "polygon" };
            var url = string.IsNullOrEmpty(apiKey) ? "https://rpc.ankr.com/multichain/" : $"https://rpc.ankr.com/multichain/{apiKey}/";
            _http = new HttpClient { BaseAddress = new Uri(url) };
            ProviderName = "AnkrOASIS";
            ProviderDescription = "Ankr multi-chain RPC and Advanced API infrastructure provider.";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.AnkrOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network);
        }

        private async Task<JObject> RpcAsync(string method, object @params)
        {
            var body = new { id = 1, jsonrpc = "2.0", method, @params };
            var resp = await _http.PostAsync("", new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json"));
            resp.EnsureSuccessStatusCode();
            var json = JObject.Parse(await resp.Content.ReadAsStringAsync());
            if (json["error"] != null && json["error"].Type != JTokenType.Null)
                throw new InvalidOperationException($"Ankr {method} returned an error: {json["error"].ToString(Formatting.None)}");
            return json;
        }

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.ActivateProviderAsync());
            var r = new OASISResult<bool>();
            try { var res = await RpcAsync("ankr_getBlockchainStats", new { blockchain = "eth" }); if (res["result"] == null || res["result"].Type == JTokenType.Null) { OASISErrorHandling.HandleError(ref r, "AnkrOASIS: ankr_getBlockchainStats returned no result."); return r; } _isActivated = true; IsProviderActivated = true; r.Result = true; r.Message = "AnkrOASIS activated"; }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Ankr activation failed: {ex.Message}", ex); }
            return r;
        }
        public override async Task<OASISResult<bool>> DeActivateProviderAsync() { if (_evm != null) return await EvmLifecycleAsync(_evm.DeActivateProviderAsync()); _isActivated = false; IsProviderActivated = false; return new OASISResult<bool> { Result = true }; }
        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().Result;
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().Result;

        // Avatar = blockchain address
        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string address, int v = 0)
        { if (_evm != null) return await _evm.LoadAvatarByProviderKeyAsync(address, v);
            var r = new OASISResult<IAvatar>();
            try
            {
                var result = await RpcAsync("ankr_getAccountBalance", new { walletAddress = address, blockchain = _blockchains });
                var avatar = new Avatar { Username = address };
                avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.AnkrOASIS] = address;
                avatar.MetaData["total_balance_usd"] = result["result"]?["totalBalanceUsd"]?.ToString() ?? "0";
                avatar.MetaData["assets"] = result["result"]?["assets"]?.ToString(Formatting.None) ?? "[]";
                r.Result = avatar;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Ankr LoadAvatar failed: {ex.Message}", ex); }
            return r;
        }

        // Holon = tx hash or NFT collection
        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string key, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0)
        { if (_evm != null) return await _evm.LoadHolonAsync(key, lc, rec, md, coe, lcfp, v);
            var r = new OASISResult<IHolon>();
            try
            {
                var holon = new Holon();
                holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.AnkrOASIS] = key;
                if (key.StartsWith("0x") && key.Length == 66)
                {
                    var result = await RpcAsync("ankr_getTransactionsByHash", new { transactionHash = key, decodeLogs = true });
                    var tx = result["result"]?["transactions"]?.First;
                    holon.Name = $"Ankr Tx {key[..10]}...";
                    holon.MetaData["hash"] = key;
                    holon.MetaData["from"] = tx?["fromAddress"]?.ToString() ?? "";
                    holon.MetaData["to"] = tx?["toAddress"]?.ToString() ?? "";
                    holon.MetaData["value"] = tx?["value"]?.ToString() ?? "0";
                }
                else
                {
                    var result = await RpcAsync("ankr_getNFTsByOwner", new { walletAddress = key, blockchain = _blockchains });
                    holon.Name = $"Ankr NFTs {key[..8]}...";
                    holon.MetaData["assets"] = result["result"]?["assets"]?.ToString(Formatting.None) ?? "[]";
                }
                r.Result = holon;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Ankr LoadHolon failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon h, bool sc = true, bool rec = true, int md = 0, bool coe = true, bool scop = false) { if (_evm != null) return await _evm.SaveHolonAsync(h, sc, rec, md, coe, scop); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it cannot save holons."); return r; }

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string k, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0)
        { if (_evm != null) return await _evm.LoadHolonsForParentAsync(k, t, lc, rec, md, cd, coe, lcfp, v);
            var r = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var result = await RpcAsync("ankr_getTransactionsByAddress", new { walletAddress = k, blockchain = _blockchains, pageSize = 20 });
                var txns = result["result"]?["transactions"] as JArray ?? new JArray();
                var holons = new List<IHolon>();
                foreach (var tx in txns)
                {
                    var holon = new Holon { Name = $"Tx {tx["hash"]?.ToString()?[..10]}..." };
                    holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.AnkrOASIS] = tx["hash"]?.ToString() ?? "";
                    holon.MetaData["from"] = tx["fromAddress"]?.ToString() ?? "";
                    holon.MetaData["to"] = tx["toAddress"]?.ToString() ?? "";
                    holon.MetaData["value"] = tx["value"]?.ToString() ?? "0";
                    holon.MetaData["blockchain"] = tx["blockchain"]?.ToString() ?? "";
                    holons.Add(holon);
                }
                r.Result = holons;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Ankr LoadHolonsForParent failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams sp, bool lc = true, bool rec = true, int md = 0, bool coe = true, int v = 0)
        { if (_evm != null) return await _evm.SearchAsync(sp, lc, rec, md, coe, v);
            var r = new OASISResult<ISearchResults>();
            try
            {
                var q = sp?.FilterByMetaData?.ContainsKey("query") == true ? sp.FilterByMetaData["query"] : "";
                var holons = new List<IHolon>();
                if (!string.IsNullOrEmpty(q))
                {
                    var hr = await LoadHolonAsync(q);
                    if (!hr.IsError && hr.Result != null) holons.Add(hr.Result);
                }
                r.Result = new SearchResults { SearchResultHolons = holons };
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, ex.Message, ex); }
            return r;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string mk, string mv, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0)
        { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(mk, mv, t, lc, rec, md, cd, coe, lcfp, v);
            if (mk == "address") return await LoadHolonsForParentAsync(mv, t, lc, rec, md, cd, coe, lcfp, v);
            var r = new OASISResult<IEnumerable<IHolon>>();
            r.Result = new List<IHolon>();
            return r;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string u, int v = 0)
        { if (_evm != null) return await _evm.ExportAllDataForAvatarByUsernameAsync(u, v);
            var r = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                var holons = new List<IHolon>();
                var txResult = await LoadHolonsForParentAsync(u);
                if (!txResult.IsError && txResult.Result != null) holons.AddRange(txResult.Result);
                var nftResult = await RpcAsync("ankr_getNFTsByOwner", new { walletAddress = u, blockchain = _blockchains });
                foreach (var nft in nftResult["result"]?["assets"] as JArray ?? new JArray())
                {
                    var h = new Holon { Name = nft["name"]?.ToString() ?? nft["tokenId"]?.ToString() ?? "" };
                    h.ProviderUniqueStorageKey[Core.Enums.ProviderType.AnkrOASIS] = $"{nft["contractAddress"]}:{nft["tokenId"]}";
                    h.MetaData["collection"] = nft["collectionName"]?.ToString() ?? "";
                    h.MetaData["image"] = nft["imageUrl"]?.ToString() ?? "";
                    holons.Add(h);
                }
                r.Result = holons;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Ankr ExportAllData failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> h) { if (_evm != null) return await _evm.ImportAsync(h); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Ankr is a read-only multi-chain RPC; data cannot be imported."); return r; }

        // ---------- boilerplate ----------
        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int v = 0) { if (_evm != null) return await _evm.LoadAvatarAsync(id, v); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it has no record keyed by an OASIS avatar Guid. Load by provider key (e.g. wallet address) instead."); return r; }
        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string u, int v = 0) => _evm != null ? await _evm.LoadAvatarByUsernameAsync(u, v) : await LoadAvatarByProviderKeyAsync(u, v);
        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.LoadAvatarByEmailAsync(e, v); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "Ankr does not support email-based lookup."); r.ErrorCode = OASISResultErrorCodes.LookupNotSupported; return r; }
        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar a) { if (_evm != null) return await _evm.SaveAvatarAsync(a); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it cannot save or update avatars."); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarAsync(id, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it cannot delete avatars."); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(string k, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarAsync(k, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it cannot delete avatars."); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string e, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarByEmailAsync(e, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it cannot delete avatars."); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string u, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarByUsernameAsync(u, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it cannot delete avatars."); return r; }
        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int v = 0) { if (_evm != null) return await _evm.LoadAllAvatarsAsync(v); var r = new OASISResult<IEnumerable<IAvatar>>(); OASISErrorHandling.HandleError(ref r, "Ankr does not support listing all avatars."); return r; }
        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonAsync(id, lc, rec, md, coe, lcfp, v); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it has no record keyed by an OASIS holon Guid. Load by provider key instead."); return r; }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int v = 0) { if (_evm != null) return await _evm.LoadAvatarDetailAsync(id, v); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.LoadAvatarDetailByEmailAsync(e, v); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string u, int v = 0) { if (_evm != null) return await _evm.LoadAvatarDetailByUsernameAsync(u, v); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail ad) { if (_evm != null) return await _evm.SaveAvatarDetailAsync(ad); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it cannot save or update avatar details."); return r; }
        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int v = 0) { if (_evm != null) return await _evm.LoadAllAvatarDetailsAsync(v); var r = new OASISResult<IEnumerable<IAvatarDetail>>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it has no OASIS avatar index to list."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType ht = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadAllHolonsAsync(ht, lc, rec, md, cd, coe, lcfp, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Ankr requires an address to load data; use LoadHolonsForParentAsync with a wallet address."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool sc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool scop = false) { if (_evm != null) return await _evm.SaveHolonsAsync(holons, sc, rec, md, cd, coe, scop); var r = new OASISResult<IEnumerable<IHolon>>(); var l = new List<IHolon>(); foreach (var h in holons) { var sr = await SaveHolonAsync(h, sc, rec, md, coe, scop); if (sr.IsError) { OASISErrorHandling.HandleError(ref r, $"Error saving holon {h.Id}: {sr.Message}"); if (!coe) return r; } else l.Add(sr.Result); } r.Result = l; return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonsForParentAsync(id, t, lc, rec, md, cd, coe, lcfp, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; holons cannot be looked up by OASIS parent Guid. Use LoadHolonsForParentAsync with a provider key."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> m, MetaKeyValuePairMatchMode mm, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(m, mm, t, lc, rec, md, cd, coe, lcfp, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it has no holon metadata index."); return r; }
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id) { if (_evm != null) return await _evm.DeleteHolonAsync(id); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it cannot delete holons."); return r; }
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string k) { if (_evm != null) return await _evm.DeleteHolonAsync(k); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "Ankr is read-only; deletion not supported."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid id, int v = 0) { if (_evm != null) return await _evm.ExportAllDataForAvatarByIdAsync(id, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it has no OASIS avatar index, so avatar data cannot be exported by id or email."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.ExportAllDataForAvatarByEmailAsync(e, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "AnkrOASIS is a read-only multi-chain RPC and data API; it has no OASIS avatar index, so avatar data cannot be exported by id or email."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int v = 0) { if (_evm != null) return await _evm.ExportAllAsync(v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Ankr requires an address to export data."); return r; }
        public override OASISResult<IAvatar> LoadAvatar(Guid id, int v = 0) => LoadAvatarAsync(id, v).Result;
        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string k, int v = 0) => LoadAvatarByProviderKeyAsync(k, v).Result;
        public override OASISResult<IAvatar> LoadAvatarByUsername(string u, int v = 0) => LoadAvatarByUsernameAsync(u, v).Result;
        public override OASISResult<IAvatar> SaveAvatar(IAvatar a) => SaveAvatarAsync(a).Result;
        public override OASISResult<bool> DeleteAvatar(Guid id, bool s = true) => DeleteAvatarAsync(id, s).Result;
        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int v = 0) => LoadAllAvatarsAsync(v).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int v = 0) => LoadAvatarDetailAsync(id, v).Result;
        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail ad) => SaveAvatarDetailAsync(ad).Result;
        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int v = 0) => LoadAllAvatarDetailsAsync(v).Result;
        public override OASISResult<IHolon> LoadHolon(Guid id, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonAsync(id, lc, rec, md, coe, lcfp, v).Result;
        public override OASISResult<IHolon> LoadHolon(string k, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonAsync(k, lc, rec, md, coe, lcfp, v).Result;
        public override OASISResult<IHolon> SaveHolon(IHolon h, bool sc = true, bool rec = true, int md = 0, bool coe = true, bool scop = false) => SaveHolonAsync(h, sc, rec, md, coe, scop).Result;
        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> h, bool sc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool scop = false) => SaveHolonsAsync(h, sc, rec, md, cd, coe, scop).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType ht = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadAllHolonsAsync(ht, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<ISearchResults> Search(ISearchParams sp, bool lc = true, bool rec = true, int md = 0, bool coe = true, int v = 0) => SearchAsync(sp, lc, rec, md, coe, v).Result;
        public override OASISResult<IHolon> DeleteHolon(Guid id) => DeleteHolonAsync(id).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid id, int v = 0) => ExportAllDataForAvatarByIdAsync(id, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string u, int v = 0) => ExportAllDataForAvatarByUsernameAsync(u, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string e, int v = 0) => ExportAllDataForAvatarByEmailAsync(e, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int v = 0) => ExportAllAsync(v).Result;
        public override OASISResult<bool> DeleteAvatar(string k, bool s = true) => DeleteAvatarAsync(k, s).Result;
        public override OASISResult<bool> DeleteAvatarByEmail(string e, bool s = true) => DeleteAvatarByEmailAsync(e, s).Result;
        public override OASISResult<bool> DeleteAvatarByUsername(string u, bool s = true) => DeleteAvatarByUsernameAsync(u, s).Result;
        public override OASISResult<IAvatar> LoadAvatarByEmail(string e, int v = 0) => LoadAvatarByEmailAsync(e, v).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string e, int v = 0) => LoadAvatarDetailByEmailAsync(e, v).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string u, int v = 0) => LoadAvatarDetailByUsernameAsync(u, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonsForParentAsync(id, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string k, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonsForParentAsync(k, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string mk, string mv, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonsByMetaDataAsync(mk, mv, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> m, MetaKeyValuePairMatchMode mm, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonsByMetaDataAsync(m, mm, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IHolon> DeleteHolon(string k) => DeleteHolonAsync(k).Result;
        public override OASISResult<bool> Import(IEnumerable<IHolon> h) => ImportAsync(h).Result;
    }
}

using System;
using System.Collections.Generic;
using System.IO;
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

namespace NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS
{
    public partial class GelatoNetworkOASIS : OASISStorageProviderBase, IOASISStorageProvider
    {
        private readonly HttpClient _http;
        private readonly string _sponsorApiKey;

        public GelatoNetworkOASIS(string sponsorApiKey = "", string relayBaseUrl = "https://api.gelato.digital")
        {
            _sponsorApiKey = sponsorApiKey;
            _http = new HttpClient { BaseAddress = new Uri(relayBaseUrl.TrimEnd('/') + "/") };
            ProviderName = "GelatoNetworkOASIS";
            ProviderDescription = "Gelato Network gasless relay and Web3 functions automation provider.";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.GelatoNetworkOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain);
        }

        private async Task<JToken> GetAsync(string path)
        {
            var resp = await _http.GetAsync(path);
            resp.EnsureSuccessStatusCode();
            return JToken.Parse(await resp.Content.ReadAsStringAsync());
        }

        /// <summary>GET oracles/{chainId}/conversionRate returns { conversionRate }; a response without it is an error, not rate 0.</summary>
        private async Task<string> GetConversionRateAsync()
        {
            var rate = (await GetAsync("oracles/1/conversionRate"))["conversionRate"];
            if (rate == null || rate.Type == JTokenType.Null || string.IsNullOrEmpty(rate.ToString()))
                throw new InvalidDataException("Gelato oracles/1/conversionRate returned no conversionRate.");
            return rate.ToString();
        }

        private async Task<JToken> PostAsync(string path, object body)
        {
            var resp = await _http.PostAsync(path,
                new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json"));
            resp.EnsureSuccessStatusCode();
            return JToken.Parse(await resp.Content.ReadAsStringAsync());
        }

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.ActivateProviderAsync());
            var r = new OASISResult<bool>();
            try
            {
                // GET /oracles/{chainId}/conversionRate for a basic health check
                await GetConversionRateAsync();
                IsProviderActivated = true;
                r.Result = true;
                r.Message = "GelatoNetworkOASIS activated.";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Gelato activation failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<bool>> DeActivateProviderAsync() { if (_evm != null) return await EvmLifecycleAsync(_evm.DeActivateProviderAsync()); IsProviderActivated = false; return new OASISResult<bool> { Result = true, Message = "GelatoNetworkOASIS deactivated." }; }
        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().Result;
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().Result;

        // Avatar = Gelato relay sponsor/account (no user API; return metadata about the relay network)
        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string address, int v = 0)
        { if (_evm != null) return await _evm.LoadAvatarByProviderKeyAsync(address, v);
            var r = new OASISResult<IAvatar>();
            try
            {
                var rate = await GetConversionRateAsync();
                var avatar = new Avatar { Username = address };
                avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.GelatoNetworkOASIS] = address;
                avatar.MetaData["address"] = address;
                avatar.MetaData["conversion_rate"] = rate;
                r.Result = avatar;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Gelato LoadAvatarByProviderKey failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string u, int v = 0) => _evm != null ? await _evm.LoadAvatarByUsernameAsync(u, v) : await LoadAvatarByProviderKeyAsync(u, v);
        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int v = 0) { if (_evm != null) return await _evm.LoadAvatarAsync(id, v); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support GUID-based avatar lookup."); return r; }
        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.LoadAvatarByEmailAsync(e, v); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support email-based lookup."); r.ErrorCode = OASISResultErrorCodes.LookupNotSupported; return r; }
        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int v = 0) { if (_evm != null) return await _evm.LoadAllAvatarsAsync(v); var r = new OASISResult<IEnumerable<IAvatar>>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support bulk account enumeration."); return r; }
        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar a) { if (_evm != null) return await _evm.SaveAvatarAsync(a); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "Gelato sponsor accounts are managed on the Gelato dashboard."); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarAsync(id, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Gelato accounts cannot be deleted via API."); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(string k, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarAsync(k, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Gelato accounts cannot be deleted via API."); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string e, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarByEmailAsync(e, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support email-based deletion."); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string u, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarByUsernameAsync(u, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Gelato accounts cannot be deleted via API."); return r; }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int v = 0) { if (_evm != null) return await _evm.LoadAvatarDetailAsync(id, v); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support GUID-based avatar detail lookup."); return r; }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.LoadAvatarDetailByEmailAsync(e, v); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support email-based lookup."); return r; }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string address, int v = 0)
        { if (_evm != null) return await _evm.LoadAvatarDetailByUsernameAsync(address, v);
            var r = new OASISResult<IAvatarDetail>();
            try
            {
                var rate = await GetConversionRateAsync();
                var detail = new AvatarDetail { Username = address };
                detail.MetaData["address"] = address;
                detail.MetaData["conversion_rate"] = rate;
                r.Result = detail;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Gelato LoadAvatarDetailByUsername failed: {ex.Message}", ex); }
            return r;
        }
        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail ad) { if (_evm != null) return await _evm.SaveAvatarDetailAsync(ad); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "Gelato account details are managed on the Gelato dashboard."); return r; }
        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int v = 0) { if (_evm != null) return await _evm.LoadAllAvatarDetailsAsync(v); var r = new OASISResult<IEnumerable<IAvatarDetail>>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support bulk account enumeration."); return r; }

        // Holon = Gelato relay task
        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string taskId, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0)
        { if (_evm != null) return await _evm.LoadHolonAsync(taskId, lc, rec, md, coe, lcfp, v);
            var r = new OASISResult<IHolon>();
            try
            {
                if (string.IsNullOrWhiteSpace(taskId)) throw new ArgumentException("A Gelato task ID is required.");
                // GET tasks/status/{taskId} returns { task: { taskState, chainId, transactionHash?, blockNumber?, ... } }.
                var json = (await GetAsync($"tasks/status/{Uri.EscapeDataString(taskId)}"))["task"]
                    ?? throw new InvalidDataException($"Gelato task status for {taskId} has no task object.");
                var state = json["taskState"]?.ToString();
                if (string.IsNullOrEmpty(state)) throw new InvalidDataException($"Gelato task status for {taskId} has no taskState.");
                var holon = new Holon { Name = $"Gelato Task {taskId[..Math.Min(8, taskId.Length)]}..." };
                holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.GelatoNetworkOASIS] = taskId;
                holon.MetaData["task_id"] = taskId;
                holon.MetaData["task_state"] = state;
                // Execution fields exist only once the relay has executed the task; absent fields are not written as blanks.
                foreach (var (field, meta) in new[] { ("chainId", "chain_id"), ("target", "target"), ("transactionHash", "transaction_hash"), ("blockNumber", "block_number") })
                    if (json[field] is JToken value && value.Type != JTokenType.Null) holon.MetaData[meta] = value.ToString();
                r.Result = holon;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Gelato LoadHolon (task {taskId}) failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonAsync(id, lc, rec, md, coe, lcfp, v); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "Gelato tasks are identified by task ID string, not OASIS GUID."); return r; }

        public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon h, bool sc = true, bool rec = true, int md = 0, bool coe = true, bool scop = false)
        { if (_evm != null) return await _evm.SaveHolonAsync(h, sc, rec, md, coe, scop);
            var r = new OASISResult<IHolon>();
            try
            {
                if (h.Id == Guid.Empty) h.Id = Guid.NewGuid();
                if (string.IsNullOrEmpty(_sponsorApiKey))
                {
                    OASISErrorHandling.HandleError(ref r, "Gelato sponsored relay requires a sponsorApiKey. Construct GelatoNetworkOASIS with your API key.");
                    return r;
                }
                string Meta(string key) => h.MetaData.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value?.ToString())
                    ? value.ToString()
                    : throw new ArgumentException($"Gelato sponsored call requires holon metadata '{key}'.");
                var body = new { chainId = Meta("chain_id"), target = Meta("target"), data = Meta("data"), sponsorApiKey = _sponsorApiKey };
                var json = await PostAsync("relays/v2/sponsored-call", body);
                var taskId = json["taskId"]?.ToString();
                if (string.IsNullOrEmpty(taskId)) throw new InvalidDataException("Gelato sponsored-call response has no taskId.");
                h.ProviderUniqueStorageKey[Core.Enums.ProviderType.GelatoNetworkOASIS] = taskId;
                h.MetaData["task_id"] = taskId;
                r.Result = h;
                r.Message = $"Gelato relay task submitted: {taskId}";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Gelato SaveHolon (relay submit) failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool sc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool scop = false)
        { if (_evm != null) return await _evm.SaveHolonsAsync(holons, sc, rec, md, cd, coe, scop);
            var results = new List<IHolon>();
            var r = new OASISResult<IEnumerable<IHolon>>();
            var errors = new List<string>();
            foreach (var h in holons) { var sr = await SaveHolonAsync(h); if (!sr.IsError) results.Add(sr.Result); else { errors.Add(sr.Message); if (!coe) break; } }
            r.Result = results;
            if (errors.Count > 0) OASISErrorHandling.HandleError(ref r, $"{errors.Count} Gelato relay submission(s) failed: {string.Join(" ", errors)}");
            return r;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType ht = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadAllHolonsAsync(ht, lc, rec, md, cd, coe, lcfp, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support listing all tasks. Use LoadHolon(taskId) for a specific task."); return r; }
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id) { if (_evm != null) return await _evm.DeleteHolonAsync(id); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "Gelato relay tasks are immutable once submitted."); return r; }
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string k) { if (_evm != null) return await _evm.DeleteHolonAsync(k); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "Gelato relay tasks are immutable once submitted."); return r; }

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonsForParentAsync(id, t, lc, rec, md, cd, coe, lcfp, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Use LoadHolonsForParent(string taskId) to retrieve a task."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string taskId, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0)
        { if (_evm != null) return await _evm.LoadHolonsForParentAsync(taskId, t, lc, rec, md, cd, coe, lcfp, v);
            var h = await LoadHolonAsync(taskId);
            return new OASISResult<IEnumerable<IHolon>> { Result = h.Result != null ? new List<IHolon> { h.Result } : new List<IHolon>(), IsError = h.IsError, Message = h.Message };
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string mk, string mv, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0)
        { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(mk, mv, t, lc, rec, md, cd, coe, lcfp, v);
            if (mk == "task_id" || mk == "taskId") return await LoadHolonsForParentAsync(mv, t);
            var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, $"Gelato does not support metadata search by '{mk}'. Supported: task_id, taskId."); return r;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> m, MetaKeyValuePairMatchMode mm, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0)
        { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(m, mm, t, lc, rec, md, cd, coe, lcfp, v);
            var r = new OASISResult<IEnumerable<IHolon>>();
            var errors = new List<string>();
            foreach (var kv in m ?? new Dictionary<string, string>()) { var p = await LoadHolonsByMetaDataAsync(kv.Key, kv.Value, t); if (!p.IsError) return p; errors.Add(p.Message); }
            OASISErrorHandling.HandleError(ref r, errors.Count == 0 ? "At least one metadata key/value pair is required." : string.Join(" ", errors));
            return r;
        }

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams sp, bool lc = true, bool rec = true, int md = 0, bool coe = true, int v = 0)
        { if (_evm != null) return await _evm.SearchAsync(sp, lc, rec, md, coe, v);
            var r = new OASISResult<ISearchResults>();
            try
            {
                var results = new SearchResults();
                string query = sp?.FilterByMetaData?.ContainsKey("query") == true ? sp.FilterByMetaData["query"] : "";
                if (!string.IsNullOrEmpty(query))
                {
                    var task = await LoadHolonAsync(query);
                    if (task.IsError) { OASISErrorHandling.HandleError(ref r, task.Message); return r; }
                    results.SearchResultHolons = new List<IHolon> { task.Result };
                }
                r.Result = results;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Gelato Search failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid id, int v = 0) { if (_evm != null) return await _evm.ExportAllDataForAvatarByIdAsync(id, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Gelato export does not support OASIS GUID."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string key, int v = 0) { if (_evm != null) return await _evm.ExportAllDataForAvatarByUsernameAsync(key, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support bulk task export."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.ExportAllDataForAvatarByEmailAsync(e, v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support email-based export."); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int v = 0) { if (_evm != null) return await _evm.ExportAllAsync(v); var r = new OASISResult<IEnumerable<IHolon>>(); OASISErrorHandling.HandleError(ref r, "Gelato does not support bulk task export."); return r; }
        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons) { if (_evm != null) return await _evm.ImportAsync(holons); var r = new OASISResult<bool>(); try { foreach (var h in holons) { var s = await SaveHolonAsync(h); if (s.IsError) { OASISErrorHandling.HandleError(ref r, s.Message); return r; } } r.Result = true; } catch (Exception ex) { OASISErrorHandling.HandleError(ref r, ex.Message, ex); } return r; }

        // Sync wrappers
        public override OASISResult<IAvatar> LoadAvatar(Guid id, int v = 0) => _evm != null ? _evm.LoadAvatar(id, v) : LoadAvatarAsync(id, v).Result;
        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string k, int v = 0) => _evm != null ? _evm.LoadAvatarByProviderKey(k, v) : LoadAvatarByProviderKeyAsync(k, v).Result;
        public override OASISResult<IAvatar> LoadAvatarByUsername(string u, int v = 0) => _evm != null ? _evm.LoadAvatarByUsername(u, v) : LoadAvatarByUsernameAsync(u, v).Result;
        public override OASISResult<IAvatar> LoadAvatarByEmail(string e, int v = 0) => _evm != null ? _evm.LoadAvatarByEmail(e, v) : LoadAvatarByEmailAsync(e, v).Result;
        public override OASISResult<IAvatar> SaveAvatar(IAvatar a) => _evm != null ? _evm.SaveAvatar(a) : SaveAvatarAsync(a).Result;
        public override OASISResult<bool> DeleteAvatar(Guid id, bool s = true) => _evm != null ? _evm.DeleteAvatar(id, s) : DeleteAvatarAsync(id, s).Result;
        public override OASISResult<bool> DeleteAvatar(string k, bool s = true) => _evm != null ? _evm.DeleteAvatar(k, s) : DeleteAvatarAsync(k, s).Result;
        public override OASISResult<bool> DeleteAvatarByEmail(string e, bool s = true) => _evm != null ? _evm.DeleteAvatarByEmail(e, s) : DeleteAvatarByEmailAsync(e, s).Result;
        public override OASISResult<bool> DeleteAvatarByUsername(string u, bool s = true) => _evm != null ? _evm.DeleteAvatarByUsername(u, s) : DeleteAvatarByUsernameAsync(u, s).Result;
        // Nearby lookups read the avatars/holons held on the shared EVM storage, filtered by their Latitude/Longitude metadata.
        public NextGenSoftware.OASIS.Common.OASISResult<System.Collections.Generic.IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
        {
            if (_evm != null) return _evm.GetAvatarsNearMe(geoLat, geoLong, radiusInMeters);
            var result = new NextGenSoftware.OASIS.Common.OASISResult<System.Collections.Generic.IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IAvatar>>();
            NextGenSoftware.OASIS.Common.OASISErrorHandling.HandleError(ref result, "GelatoNetworkOASIS has no OASIS record store configured, so there is nothing to search near a location.");
            return result;
        }

        public NextGenSoftware.OASIS.Common.OASISResult<System.Collections.Generic.IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, NextGenSoftware.OASIS.API.Core.Enums.HolonType holonType = NextGenSoftware.OASIS.API.Core.Enums.HolonType.All)
        {
            if (_evm != null) return _evm.GetHolonsNearMe(geoLat, geoLong, radiusInMeters, holonType);
            var result = new NextGenSoftware.OASIS.Common.OASISResult<System.Collections.Generic.IEnumerable<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>>();
            NextGenSoftware.OASIS.Common.OASISErrorHandling.HandleError(ref result, "GelatoNetworkOASIS has no OASIS record store configured, so there is nothing to search near a location.");
            return result;
        }

        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int v = 0) => _evm != null ? _evm.LoadAllAvatars(v) : LoadAllAvatarsAsync(v).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int v = 0) => _evm != null ? _evm.LoadAvatarDetail(id, v) : LoadAvatarDetailAsync(id, v).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string e, int v = 0) => _evm != null ? _evm.LoadAvatarDetailByEmail(e, v) : LoadAvatarDetailByEmailAsync(e, v).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string u, int v = 0) => _evm != null ? _evm.LoadAvatarDetailByUsername(u, v) : LoadAvatarDetailByUsernameAsync(u, v).Result;
        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail ad) => _evm != null ? _evm.SaveAvatarDetail(ad) : SaveAvatarDetailAsync(ad).Result;
        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int v = 0) => _evm != null ? _evm.LoadAllAvatarDetails(v) : LoadAllAvatarDetailsAsync(v).Result;
        public override OASISResult<IHolon> LoadHolon(Guid id, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) => _evm != null ? _evm.LoadHolon(id, lc, rec, md, coe, lcfp, v) : LoadHolonAsync(id, lc, rec, md, coe, lcfp, v).Result;
        public override OASISResult<IHolon> LoadHolon(string k, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) => _evm != null ? _evm.LoadHolon(k, lc, rec, md, coe, lcfp, v) : LoadHolonAsync(k, lc, rec, md, coe, lcfp, v).Result;
        public override OASISResult<IHolon> SaveHolon(IHolon h, bool sc = true, bool rec = true, int md = 0, bool coe = true, bool scop = false) => _evm != null ? _evm.SaveHolon(h, sc, rec, md, coe, scop) : SaveHolonAsync(h, sc, rec, md, coe, scop).Result;
        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> h, bool sc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool scop = false) => _evm != null ? _evm.SaveHolons(h, sc, rec, md, cd, coe, scop) : SaveHolonsAsync(h, sc, rec, md, cd, coe, scop).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType ht = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => _evm != null ? _evm.LoadAllHolons(ht, lc, rec, md, cd, coe, lcfp, v) : LoadAllHolonsAsync(ht, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IHolon> DeleteHolon(Guid id) => _evm != null ? _evm.DeleteHolon(id) : DeleteHolonAsync(id).Result;
        public override OASISResult<IHolon> DeleteHolon(string k) => _evm != null ? _evm.DeleteHolon(k) : DeleteHolonAsync(k).Result;
        public override OASISResult<ISearchResults> Search(ISearchParams sp, bool lc = true, bool rec = true, int md = 0, bool coe = true, int v = 0) => _evm != null ? _evm.Search(sp, lc, rec, md, coe, v) : SearchAsync(sp, lc, rec, md, coe, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => _evm != null ? _evm.LoadHolonsForParent(id, t, lc, rec, md, cd, coe, lcfp, v) : LoadHolonsForParentAsync(id, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string k, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => _evm != null ? _evm.LoadHolonsForParent(k, t, lc, rec, md, cd, coe, lcfp, v) : LoadHolonsForParentAsync(k, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string mk, string mv, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => _evm != null ? _evm.LoadHolonsByMetaData(mk, mv, t, lc, rec, md, cd, coe, lcfp, v) : LoadHolonsByMetaDataAsync(mk, mv, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> m, MetaKeyValuePairMatchMode mm, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => _evm != null ? _evm.LoadHolonsByMetaData(m, mm, t, lc, rec, md, cd, coe, lcfp, v) : LoadHolonsByMetaDataAsync(m, mm, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<bool> Import(IEnumerable<IHolon> h) => _evm != null ? _evm.Import(h) : ImportAsync(h).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid id, int v = 0) => _evm != null ? _evm.ExportAllDataForAvatarById(id, v) : ExportAllDataForAvatarByIdAsync(id, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string u, int v = 0) => _evm != null ? _evm.ExportAllDataForAvatarByUsername(u, v) : ExportAllDataForAvatarByUsernameAsync(u, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string e, int v = 0) => _evm != null ? _evm.ExportAllDataForAvatarByEmail(e, v) : ExportAllDataForAvatarByEmailAsync(e, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int v = 0) => _evm != null ? _evm.ExportAll(v) : ExportAllAsync(v).Result;
    }
}

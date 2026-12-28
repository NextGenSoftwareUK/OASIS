using System;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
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
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;

namespace NextGenSoftware.OASIS.API.Providers.ConnextOASIS
{
    /// <summary>Connext — modular cross-chain interoperability using xApps and NXTP protocol.</summary>
    public partial class ConnextOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISNETProvider, IOASISBlockchainStorageProvider
    {
        private readonly HttpClient _http;
        private readonly string _postgrestUrl;
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }
        private readonly string _rpcUrl;

        public ConnextOASIS(string postgrestUrl = "https://postgrest.mainnet.connext.ninja", string rpcUrl = null)
        {
            _rpcUrl = rpcUrl;
            _postgrestUrl = postgrestUrl?.TrimEnd('/') ?? "https://postgrest.mainnet.connext.ninja";
            _http = new HttpClient { BaseAddress = new Uri(_postgrestUrl + "/") };
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            ProviderName = "ConnextOASIS";
            ProviderDescription = "Connext Modular Cross-Chain Interoperability Provider";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.ConnextOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain);
        }

        /// <summary>Connext exposes cross-chain transfer data (read by transfer id and through CQL), not an OASIS record store:
        /// avatar and holon storage members fail explicitly instead of acknowledging writes that are never persisted.</summary>
        private static OASISResult<T> NoRecordStore<T>()
        {
            var result = new OASISResult<T>();
            OASISErrorHandling.HandleError(ref result, "ConnextOASIS has no OASIS record store; it reads Connext transfers by transfer id.");
            return result;
        }

        private async Task<T> GetAsync<T>(string path)
        {
            if (publicMessages != null)
                throw new InvalidOperationException("The public Connext profile admits exact CQL event reads.");

            var response = await _http.GetAsync(path);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<T>(json);
        }

        public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
        public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().GetAwaiter().GetResult();

        public override async Task<OASISResult<bool>> ActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.ActivateProviderAsync());
            ObjectDisposedException.ThrowIf(disposed, this);
            if (publicMessages != null)
                return await ActivateQuerySourceAsync(CancellationToken.None);

            var r = new OASISResult<bool>();
            try
            {
                if (_isActivated) { r.Result = true; r.Message = "ConnextOASIS already activated"; return r; }
                // Health check: GET /transfers?limit=1
                var response = await _http.GetAsync("transfers?limit=1");
                response.EnsureSuccessStatusCode();
                _isActivated = true;
                r.Result = true;
                r.Message = "ConnextOASIS activated successfully — PostgREST API reachable";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"ConnextOASIS activation failed: {ex.Message}", ex); }
            return r;
        }

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        { if (_evm != null) return await EvmLifecycleAsync(_evm.DeActivateProviderAsync());
            if (publicMessages != null)
                IsProviderActivated = false;

            var r = new OASISResult<bool>();
            try { _isActivated = false; _http.Dispose(); r.Result = true; r.Message = "ConnextOASIS deactivated"; }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"ConnextOASIS deactivation failed: {ex.Message}", ex); }
            return r;
        }

        // LoadHolonAsync(string key): key = transfer ID → GET /transfers?transfer_id=eq.{id}
        public override async Task<OASISResult<IHolon>> LoadHolonAsync(string key, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0)
        { if (_evm != null) return await _evm.LoadHolonAsync(key, lc, rec, md, coe, lcfp, v);
            var r = new OASISResult<IHolon>();
            try
            {
                var json = await GetAsync<JArray>($"transfers?transfer_id=eq.{Uri.EscapeDataString(key)}");
                var holon = new Holon();
                holon.ProviderUniqueStorageKey[Core.Enums.ProviderType.ConnextOASIS] = key;
                if (json != null && json.Count > 0)
                {
                    var transfer = json[0];
                    holon.Name = transfer["transfer_id"]?.ToString() ?? key;
                    if (holon.MetaData == null) holon.MetaData = new Dictionary<string, object>();
                    holon.MetaData["connext_transfer_id"] = transfer["transfer_id"]?.ToString() ?? key;
                    holon.MetaData["connext_status"] = transfer["status"]?.ToString() ?? "";
                    holon.MetaData["connext_origin_domain"] = transfer["origin_domain"]?.ToString() ?? "";
                    holon.MetaData["connext_destination_domain"] = transfer["destination_domain"]?.ToString() ?? "";
                    holon.MetaData["connext_origin_sender"] = transfer["origin_sender"]?.ToString() ?? "";
                    holon.MetaData["connext_xcall_timestamp"] = transfer["xcall_timestamp"]?.ToString() ?? "";
                    holon.MetaData["connext_raw"] = transfer.ToString();
                }
                r.Result = holon;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"ConnextOASIS LoadHolonAsync(key) failed for key={key}: {ex.Message}", ex); }
            return r;
        }

        // SaveHolonAsync: record intent to bridge; store transfer metadata (actual xcall needs on-chain)
        public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon h, bool sc = true, bool rec = true, int md = 0, bool coe = true, bool scop = false) { if (_evm != null) return await _evm.SaveHolonAsync(h, sc, rec, md, coe, scop); if (publicMessages != null) return PublicProfileWriteRejected<IHolon>(); return NoRecordStore<IHolon>(); }

        public override async Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0) { if (_evm != null) return await _evm.LoadAvatarAsync(id, version); return NoRecordStore<IAvatar>(); }
        public override async Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string u, int v = 0) { if (_evm != null) return await _evm.LoadAvatarByUsernameAsync(u, v); return NoRecordStore<IAvatar>(); }
        public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar a) { if (_evm != null) return await _evm.SaveAvatarAsync(a); if (publicMessages != null) return PublicProfileWriteRejected<IAvatar>(); return NoRecordStore<IAvatar>(); }
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(Guid id, bool soft = true) { if (_evm != null) return await _evm.DeleteAvatarAsync(id, soft); if (publicMessages != null) return PublicProfileWriteRejected<bool>(); return NoRecordStore<bool>(); }
        public override async Task<OASISResult<IEnumerable<IAvatar>>> LoadAllAvatarsAsync(int v = 0) { if (_evm != null) return await _evm.LoadAllAvatarsAsync(v); return NoRecordStore<IEnumerable<IAvatar>>(); }
        public override async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonAsync(id, lc, rec, md, coe, lcfp, v); return NoRecordStore<IHolon>(); }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadAllHolonsAsync(HolonType ht = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadAllHolonsAsync(ht, lc, rec, md, cd, coe, lcfp, v); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool sc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool scop = false) { if (_evm != null) return await _evm.SaveHolonsAsync(holons, sc, rec, md, cd, coe, scop); if (publicMessages != null) return PublicProfileWriteRejected<IEnumerable<IHolon>>(); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams sp, bool lc = true, bool rec = true, int md = 0, bool coe = true, int v = 0) { if (_evm != null) return await _evm.SearchAsync(sp, lc, rec, md, coe, v); return NoRecordStore<ISearchResults>(); }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int v = 0) { if (_evm != null) return await _evm.LoadAvatarDetailAsync(id, v); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "ConnextOASIS does not support avatar detail storage"); return r; }
        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail ad) { if (_evm != null) return await _evm.SaveAvatarDetailAsync(ad); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "ConnextOASIS does not support avatar detail storage"); return r; }
        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int v = 0) { if (_evm != null) return await _evm.LoadAllAvatarDetailsAsync(v); return NoRecordStore<IEnumerable<IAvatarDetail>>(); }
        public override async Task<OASISResult<IAvatar>> LoadAvatarByProviderKeyAsync(string k, int v = 0) => _evm != null ? await _evm.LoadAvatarByProviderKeyAsync(k, v) : await LoadAvatarByUsernameAsync(k, v);
        public override async Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.LoadAvatarByEmailAsync(e, v); var r = new OASISResult<IAvatar>(); OASISErrorHandling.HandleError(ref r, "Not supported"); r.ErrorCode = OASISResultErrorCodes.LookupNotSupported; return r; }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.LoadAvatarDetailByEmailAsync(e, v); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string u, int v = 0) { if (_evm != null) return await _evm.LoadAvatarDetailByUsernameAsync(u, v); var r = new OASISResult<IAvatarDetail>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarAsync(string k, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarAsync(k, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarByEmailAsync(string e, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarByEmailAsync(e, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<bool>> DeleteAvatarByUsernameAsync(string u, bool s = true) { if (_evm != null) return await _evm.DeleteAvatarByUsernameAsync(u, s); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(Guid id, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonsForParentAsync(id, t, lc, rec, md, cd, coe, lcfp, v); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentAsync(string k, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonsForParentAsync(k, t, lc, rec, md, cd, coe, lcfp, v); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(string mk, string mv, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(mk, mv, t, lc, rec, md, cd, coe, lcfp, v); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByMetaDataAsync(Dictionary<string, string> m, MetaKeyValuePairMatchMode mm, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) { if (_evm != null) return await _evm.LoadHolonsByMetaDataAsync(m, mm, t, lc, rec, md, cd, coe, lcfp, v); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id) { if (_evm != null) return await _evm.DeleteHolonAsync(id); if (publicMessages != null) return PublicProfileWriteRejected<IHolon>(); return NoRecordStore<IHolon>(); }
        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string k) { if (_evm != null) return await _evm.DeleteHolonAsync(k); var r = new OASISResult<IHolon>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> h) { if (_evm != null) return await _evm.ImportAsync(h); var r = new OASISResult<bool>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid id, int v = 0) { if (_evm != null) return await _evm.ExportAllDataForAvatarByIdAsync(id, v); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string u, int v = 0) { if (_evm != null) return await _evm.ExportAllDataForAvatarByUsernameAsync(u, v); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string e, int v = 0) { if (_evm != null) return await _evm.ExportAllDataForAvatarByEmailAsync(e, v); return NoRecordStore<IEnumerable<IHolon>>(); }
        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int v = 0) { if (_evm != null) return await _evm.ExportAllAsync(v); return NoRecordStore<IEnumerable<IHolon>>(); }

        public override OASISResult<IAvatar> LoadAvatar(Guid id, int v = 0) => LoadAvatarAsync(id, v).Result;
        public override OASISResult<IAvatar> LoadAvatarByProviderKey(string k, int v = 0) => LoadAvatarByProviderKeyAsync(k, v).Result;
        public override OASISResult<IAvatar> LoadAvatarByUsername(string u, int v = 0) => LoadAvatarByUsernameAsync(u, v).Result;
        public override OASISResult<IAvatar> LoadAvatarByEmail(string e, int v = 0) => LoadAvatarByEmailAsync(e, v).Result;
        public override OASISResult<IEnumerable<IAvatar>> LoadAllAvatars(int v = 0) => LoadAllAvatarsAsync(v).Result;
        public override OASISResult<IAvatar> SaveAvatar(IAvatar a) => SaveAvatarAsync(a).Result;
        public override OASISResult<bool> DeleteAvatar(Guid id, bool s = true) => DeleteAvatarAsync(id, s).Result;
        public override OASISResult<bool> DeleteAvatar(string k, bool s = true) => DeleteAvatarAsync(k, s).Result;
        public override OASISResult<bool> DeleteAvatarByEmail(string e, bool s = true) => DeleteAvatarByEmailAsync(e, s).Result;
        public override OASISResult<bool> DeleteAvatarByUsername(string u, bool s = true) => DeleteAvatarByUsernameAsync(u, s).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetail(Guid id, int v = 0) => LoadAvatarDetailAsync(id, v).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByEmail(string e, int v = 0) => LoadAvatarDetailByEmailAsync(e, v).Result;
        public override OASISResult<IAvatarDetail> LoadAvatarDetailByUsername(string u, int v = 0) => LoadAvatarDetailByUsernameAsync(u, v).Result;
        public override OASISResult<IEnumerable<IAvatarDetail>> LoadAllAvatarDetails(int v = 0) => LoadAllAvatarDetailsAsync(v).Result;
        public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail ad) => SaveAvatarDetailAsync(ad).Result;
        public override OASISResult<ISearchResults> Search(ISearchParams sp, bool lc = true, bool rec = true, int md = 0, bool coe = true, int v = 0) => SearchAsync(sp, lc, rec, md, coe, v).Result;
        public override OASISResult<IHolon> LoadHolon(Guid id, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonAsync(id, lc, rec, md, coe, lcfp, v).Result;
        public override OASISResult<IHolon> LoadHolon(string k, bool lc = true, bool rec = true, int md = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonAsync(k, lc, rec, md, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(Guid id, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonsForParentAsync(id, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsForParent(string k, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonsForParentAsync(k, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(string mk, string mv, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonsByMetaDataAsync(mk, mv, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadHolonsByMetaData(Dictionary<string, string> m, MetaKeyValuePairMatchMode mm, HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadHolonsByMetaDataAsync(m, mm, t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IEnumerable<IHolon>> LoadAllHolons(HolonType t = HolonType.All, bool lc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool lcfp = false, int v = 0) => LoadAllHolonsAsync(t, lc, rec, md, cd, coe, lcfp, v).Result;
        public override OASISResult<IHolon> SaveHolon(IHolon h, bool sc = true, bool rec = true, int md = 0, bool coe = true, bool scop = false) => SaveHolonAsync(h, sc, rec, md, coe, scop).Result;
        public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool sc = true, bool rec = true, int md = 0, int cd = 0, bool coe = true, bool scop = false) => SaveHolonsAsync(holons, sc, rec, md, cd, coe, scop).Result;
        public override OASISResult<IHolon> DeleteHolon(Guid id) { if (_evm != null) return _evm.DeleteHolon(id); var r = DeleteHolonAsync(id).Result; return new OASISResult<IHolon> { IsError = r.IsError, Message = r.Message }; }
        public override OASISResult<IHolon> DeleteHolon(string k) { if (_evm != null) return _evm.DeleteHolon(k); var r = DeleteHolonAsync(k).Result; return new OASISResult<IHolon> { IsError = r.IsError, Message = r.Message }; }
        public override OASISResult<bool> Import(IEnumerable<IHolon> h) => ImportAsync(h).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid id, int v = 0) => ExportAllDataForAvatarByIdAsync(id, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string u, int v = 0) => ExportAllDataForAvatarByUsernameAsync(u, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string e, int v = 0) => ExportAllDataForAvatarByEmailAsync(e, v).Result;
        public override OASISResult<IEnumerable<IHolon>> ExportAll(int v = 0) => ExportAllAsync(v).Result;

        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long lat, long lon, int radius)
            => _evm != null ? _evm.GetAvatarsNearMe(lat, lon, radius) : NoRecordStore<IEnumerable<IAvatar>>();
        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long lat, long lon, int radius, HolonType t)
            => _evm != null ? _evm.GetHolonsNearMe(lat, lon, radius, t) : NoRecordStore<IEnumerable<IHolon>>();

        public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest req) => SendTokenAsync(req).GetAwaiter().GetResult();
        /// <summary>Signs and sends a transfer on the origin EVM chain behind the RPC endpoint: native coin when FromTokenAddress
        /// is empty, otherwise an ERC-20 transfer. Waits for the receipt and fails when the transaction reverts.</summary>
        public async Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest req)
        {
            var r = new OASISResult<ITransactionResponse>();
            try
            {
                if (string.IsNullOrWhiteSpace(_rpcUrl)) { OASISErrorHandling.HandleError(ref r, "Pass an EVM rpcUrl to ConnextOASIS to send tokens."); return r; }
                if (req == null || string.IsNullOrWhiteSpace(req.ToWalletAddress) || string.IsNullOrWhiteSpace(req.OwnerPrivateKey) || req.Amount <= 0)
                { OASISErrorHandling.HandleError(ref r, "ToWalletAddress, OwnerPrivateKey and a positive Amount are required."); return r; }
                var probe = new Nethereum.Web3.Web3(_rpcUrl);
                var chainId = (await probe.Eth.ChainId.SendRequestAsync()).Value;
                var account = new Nethereum.Web3.Accounts.Account(req.OwnerPrivateKey, chainId);
                if (!string.IsNullOrWhiteSpace(req.FromWalletAddress) && !string.Equals(req.FromWalletAddress, account.Address, StringComparison.OrdinalIgnoreCase))
                { OASISErrorHandling.HandleError(ref r, "FromWalletAddress does not match OwnerPrivateKey."); return r; }
                var web3 = new Nethereum.Web3.Web3(account, _rpcUrl);
                Nethereum.RPC.Eth.DTOs.TransactionReceipt receipt;
                if (string.IsNullOrWhiteSpace(req.FromTokenAddress))
                    receipt = await web3.Eth.GetEtherTransferService().TransferEtherAndWaitForReceiptAsync(req.ToWalletAddress, req.Amount);
                else
                {
                    var token = web3.Eth.ERC20.GetContractService(req.FromTokenAddress);
                    int decimals = await token.DecimalsQueryAsync();
                    receipt = await token.TransferRequestAndWaitForReceiptAsync(req.ToWalletAddress, Nethereum.Util.UnitConversion.Convert.ToWei(req.Amount, decimals));
                }
                if (receipt.Status?.Value != 1) { OASISErrorHandling.HandleError(ref r, $"Transfer {receipt.TransactionHash} reverted."); return r; }
                r.Result = new TransactionResponse { TransactionResult = receipt.TransactionHash };
                r.Message = $"Transfer mined in block {receipt.BlockNumber.Value}.";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error sending token: {ex.Message}", ex); }
            return r;
        }
        public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest req) => MintTokenAsync(req).GetAwaiter().GetResult();
        public async Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest req) { if (_evm != null) return await _evm.MintTokenAsync(req); var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest req) => BurnTokenAsync(req).GetAwaiter().GetResult();
        public async Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest req) { if (_evm != null) return await _evm.BurnTokenAsync(req); var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest req) => LockTokenAsync(req).GetAwaiter().GetResult();
        public async Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest req) { if (_evm != null) return await _evm.LockTokenAsync(req); var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest req) => UnlockTokenAsync(req).GetAwaiter().GetResult();
        public async Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest req) { if (_evm != null) return await _evm.UnlockTokenAsync(req); var r = new OASISResult<ITransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest req) => GetBalanceAsync(req).GetAwaiter().GetResult();
        /// <summary>Native balance of the wallet on the EVM chain behind the optional RPC endpoint (eth_getBalance).</summary>
        public async Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest req)
        {
            var r = new OASISResult<double>();
            try
            {
                if (string.IsNullOrWhiteSpace(_rpcUrl)) { OASISErrorHandling.HandleError(ref r, "Pass an EVM rpcUrl to ConnextOASIS to read wallet balances."); return r; }
                if (string.IsNullOrWhiteSpace(req?.WalletAddress)) { OASISErrorHandling.HandleError(ref r, "WalletAddress is required."); return r; }
                var wei = await new Nethereum.Web3.Web3(_rpcUrl).Eth.GetBalance.SendRequestAsync(req.WalletAddress);
                r.Result = (double)Nethereum.Util.UnitConversion.Convert.FromWei(wei.Value);
                r.Message = "Native balance read over JSON-RPC (eth_getBalance).";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error reading balance: {ex.Message}", ex); }
            return r;
        }
        public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest req) => GetTransactionsAsync(req).GetAwaiter().GetResult();
        /// <summary>Transfers whose origin sender is the wallet, newest first, from the Connext PostgREST transfers table.</summary>
        public async Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest req)
        {
            var r = new OASISResult<IList<IWalletTransaction>>();
            try
            {
                if (string.IsNullOrWhiteSpace(req?.WalletAddress)) { OASISErrorHandling.HandleError(ref r, "WalletAddress is required."); return r; }
                var rows = await GetAsync<JArray>($"transfers?origin_sender=eq.{Uri.EscapeDataString(req.WalletAddress)}&order=xcall_timestamp.desc&limit=100");
                var list = new List<IWalletTransaction>();
                foreach (var row in rows ?? new JArray())
                {
                    var id = row["transfer_id"]?.ToString() ?? "";
                    long.TryParse(row["xcall_timestamp"]?.ToString(), out var ts);
                    list.Add(new NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response.WalletTransaction
                    {
                        TransactionId = new Guid(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)).AsSpan(0, 16)),
                        NativeTransactionId = id,
                        FromWalletAddress = row["origin_sender"]?.ToString(),
                        ToWalletAddress = row["destination_domain"]?.ToString(),
                        NativeOperation = "xcall",
                        NativeExecutionResult = row["status"]?.ToString(),
                        ProviderType = Core.Enums.ProviderType.ConnextOASIS,
                        CreatedDate = ts > 0 ? DateTimeOffset.FromUnixTimeSeconds(ts).UtcDateTime : default,
                        Description = $"Connext transfer {id} from domain {row["origin_domain"]} to domain {row["destination_domain"]}"
                    });
                }
                r.Result = list; r.Message = $"Retrieved {list.Count} Connext transfers.";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error reading Connext transfers: {ex.Message}", ex); }
            return r;
        }
        public OASISResult<IKeyPairAndWallet> GenerateKeyPair() => GenerateKeyPairAsync().GetAwaiter().GetResult();
        public Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync()
        {
            // Connext runs on EVM chains: secp256k1 key, address derived from the public key.
            var key = Nethereum.Signer.EthECKey.GenerateKey();
            var r = new OASISResult<IKeyPairAndWallet>(new NextGenSoftware.Utilities.KeyHelper.KeyPairAndWallet { PrivateKey = key.GetPrivateKey(), PublicKey = Convert.ToHexString(key.GetPubKey()).ToLowerInvariant(), WalletAddressLegacy = key.GetPublicAddress() }) { Message = "EVM secp256k1 key pair generated." };
            return Task.FromResult(r);
        }
        /// <summary>New BIP-39 (12 words) EVM account at m/44'/60'/0'/0/0 for the Connext origin chain; PublicKey is the address.</summary>
        public Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(System.Threading.CancellationToken token = default)
        {
            var r = new OASISResult<(string, string, string)>();
            try
            {
                string words = new NBitcoin.Mnemonic(NBitcoin.Wordlist.English, NBitcoin.WordCount.Twelve).ToString();
                var account = new Nethereum.HdWallet.Wallet(words, null).GetAccount(0);
                r.Result = (account.Address, account.PrivateKey, words);
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error creating account: {ex.Message}", ex); }
            return Task.FromResult(r);
        }
        /// <summary>Restores the EVM account at m/44'/60'/0'/0/0 from a BIP-39 seed phrase; PublicKey is the address.</summary>
        public Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seed, System.Threading.CancellationToken token = default)
        {
            var r = new OASISResult<(string, string)>();
            try
            {
                if (string.IsNullOrWhiteSpace(seed)) { OASISErrorHandling.HandleError(ref r, "seedPhrase is required."); return Task.FromResult(r); }
                var account = new Nethereum.HdWallet.Wallet(seed.Trim(), null).GetAccount(0);
                r.Result = (account.Address, account.PrivateKey);
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error restoring account: {ex.Message}", ex); }
            return Task.FromResult(r);
        }
        public async Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amt, string addr, string key) { if (_evm != null) return await _evm.WithdrawAsync(amt, addr, key); var r = new OASISResult<BridgeTransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amt, string addr) { if (_evm != null) return await _evm.DepositAsync(amt, addr); var r = new OASISResult<BridgeTransactionResponse>(); OASISErrorHandling.HandleError(ref r, "Not supported"); return r; }
        public async Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string hash, System.Threading.CancellationToken token = default)
        {
            var r = new OASISResult<BridgeTransactionStatus>();
            try
            {
                // The id is the Connext transfer id or the origin xcall transaction hash.
                var e = Uri.EscapeDataString(hash ?? "");
                var rows = await GetAsync<JArray>($"transfers?transfer_id=eq.{e}");
                if (rows == null || rows.Count == 0) rows = await GetAsync<JArray>($"transfers?xcall_transaction_hash=eq.{e}");
                if (rows == null || rows.Count == 0) { r.Result = BridgeTransactionStatus.NotFound; return r; }
                var status = rows[0]["status"]?.ToString() ?? "";
                r.Result = status.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) || status.Equals("Executed", StringComparison.OrdinalIgnoreCase) || status.Equals("Reconciled", StringComparison.OrdinalIgnoreCase)
                    ? BridgeTransactionStatus.Completed
                    : status.Contains("Fail", StringComparison.OrdinalIgnoreCase) ? BridgeTransactionStatus.Failed : BridgeTransactionStatus.Pending;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error reading Connext transfer status: {ex.Message}", ex); }
            return r;
        }
    }
}

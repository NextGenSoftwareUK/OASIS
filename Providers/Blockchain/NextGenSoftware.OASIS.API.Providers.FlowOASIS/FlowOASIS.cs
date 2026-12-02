using System;
using System.Collections.Generic;
using System.Globalization;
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
using KeyPairAndWallet = NextGenSoftware.Utilities.KeyHelper.KeyPairAndWallet;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS
{
    /// <summary>
    /// Flow OASIS provider. Records are encrypted and stored in the OasisKv Cadence contract (SdkBridge/OasisKv.cdc):
    /// reads are scripts, writes are transactions signed by the account that holds the contract's Admin resource and are
    /// acknowledged only once sealed. The previous implementation echoed writes back and returned blank records.
    /// </summary>
    public class FlowOASIS : NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.KeyValueStorageProviderBase, IOASISNETProvider, IOASISBlockchainStorageProvider
    {
        /// <summary>Unconfigured provider: every storage call fails explicitly until an access node, OasisKv contract,
        /// signer and record encryption key are supplied.</summary>
        public FlowOASIS(string rpcUrl = "https://rest-mainnet.onflow.org")
            : this(new UnconfiguredFlowBackend(), rpcUrl) { }

        /// <param name="accessNodeRestUrl">Flow access node REST API, for example http://127.0.0.1:8888 for the emulator.</param>
        /// <param name="contractAddress">Account that holds the OasisKv contract.</param>
        /// <param name="signerAddress">Account that holds the OasisKv Admin resource (the deploying account).</param>
        /// <param name="signerPrivateKeyHex">Key of that account; it signs every write.</param>
        /// <param name="encryptionKey">32-byte record encryption key: contract storage is public.</param>
        public FlowOASIS(string accessNodeRestUrl, string contractAddress, string signerAddress, string signerPrivateKeyHex, byte[] encryptionKey,
            int signerKeyIndex = 0, string signatureAlgorithm = "ECDSA_P256")
            : this(new NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.PrivateKeyValueBackend(
                new FlowLedgerKeyValueBackend(new FlowSdkBridge(), accessNodeRestUrl, contractAddress, signerAddress, signerPrivateKeyHex,
                    signerKeyIndex, signatureAlgorithm),
                encryptionKey ?? throw new ArgumentNullException(nameof(encryptionKey)), compress: true), accessNodeRestUrl) { }

        private static readonly HttpClient RestClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        private readonly string _accessNodeRestUrl;

        private FlowOASIS(NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IKeyValueBackend backend, string accessNodeRestUrl = null) : base(backend)
        {
            _accessNodeRestUrl = (accessNodeRestUrl ?? "https://rest-mainnet.onflow.org").TrimEnd('/');
            ProviderName = "FlowOASIS";
            ProviderDescription = "Flow provider — Flow blockchain for NFTs and gaming; records in the OasisKv Cadence contract.";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.FlowOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain));
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage));
        }

        private sealed class UnconfiguredFlowBackend : NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IKeyValueBackend
        {
            private static Exception Missing() => new InvalidOperationException(
                "Flow storage requires an explicit access node, OasisKv contract, signer key and record encryption key.");
            public Task<string> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromException<string>(Missing());
            public Task PutAsync(string key, string value, CancellationToken cancellationToken = default) => Task.FromException(Missing());
            public Task DeleteAsync(string key, CancellationToken cancellationToken = default) => Task.FromException(Missing());
            public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default) => Task.FromException<IReadOnlyList<string>>(Missing());
            public Task VerifyAsync(CancellationToken cancellationToken = default) => Task.FromException(Missing());
        }

        // ── IOASISNETProvider ─────────────────────────────────────────────────

        /// <summary>Avatars whose stored Latitude/Longitude metadata lie within the radius (coordinates are micro-degrees).</summary>
        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long lat, long lon, int radius)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            var all = LoadAllAvatars();
            if (all.IsError || all.Result == null) { OASISErrorHandling.HandleError(ref result, $"Error loading Flow avatars: {all.Message}", all.Exception); return result; }
            var nearby = new List<IAvatar>();
            foreach (var avatar in all.Result) if (Within(avatar?.MetaData, lat, lon, radius)) nearby.Add(avatar);
            result.Result = nearby;
            return result;
        }

        /// <summary>Holons whose stored Latitude/Longitude metadata lie within the radius (coordinates are micro-degrees).</summary>
        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long lat, long lon, int radius, HolonType holonType = HolonType.All)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            var all = LoadAllHolons(holonType);
            if (all.IsError || all.Result == null) { OASISErrorHandling.HandleError(ref result, $"Error loading Flow holons: {all.Message}", all.Exception); return result; }
            var nearby = new List<IHolon>();
            foreach (var holon in all.Result) if (Within(holon?.MetaData, lat, lon, radius)) nearby.Add(holon);
            result.Result = nearby;
            return result;
        }

        private static bool Within(IDictionary<string, object> metaData, long lat, long lon, int radius)
            => metaData != null
               && metaData.TryGetValue("Latitude", out var latValue) && metaData.TryGetValue("Longitude", out var lonValue)
               && double.TryParse(latValue?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
               && double.TryParse(lonValue?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var b)
               && GeoHelper.CalculateDistance(lat / 1e6d, lon / 1e6d, a, b) <= radius;

        // ── IOASISBlockchainStorageProvider ───────────────────────────────────

        public async Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request)
        {
            var r = new OASISResult<ITransactionResponse>();
            try
            {
                if (request == null || string.IsNullOrWhiteSpace(request.FromWalletAddress) || string.IsNullOrWhiteSpace(request.ToWalletAddress) || string.IsNullOrWhiteSpace(request.OwnerPrivateKey) || request.Amount <= 0)
                { OASISErrorHandling.HandleError(ref r, "FromWalletAddress, ToWalletAddress, OwnerPrivateKey and a positive Amount are required."); return r; }
                var host = new Uri(_accessNodeRestUrl).Host;
                var network = Uri.CheckHostName(host) != UriHostNameType.Dns || host == "localhost" || host.StartsWith("127.") ? "emulator"
                    : _accessNodeRestUrl.Contains("testnet", StringComparison.OrdinalIgnoreCase) ? "testnet" : "mainnet";
                var result = await new FlowSdkBridge().InvokeAsync(new
                {
                    operation = "transferFlow",
                    endpoint = _accessNodeRestUrl,
                    network,
                    signer = new { address = request.FromWalletAddress, privateKey = request.OwnerPrivateKey, keyId = 0, algorithm = "ECDSA_P256" },
                    to = request.ToWalletAddress,
                    amount = request.Amount.ToString("0.########", CultureInfo.InvariantCulture)
                });
                r.Result = new NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses.TransactionResponse { TransactionResult = result.GetProperty("transactionId").GetString() };
                r.Message = "FLOW transferred by a sealed Flow transaction signed through the pinned FCL bridge.";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error sending FLOW: {ex.Message}", ex); }
            return r;
        }

        public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) => SendTokenAsync(request).Result;

        public async Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request)
        {
            var r = new OASISResult<ITransactionResponse>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS MintTokenAsync not yet implemented");
            return r;
        }

        public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) => MintTokenAsync(request).Result;

        public async Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request)
        {
            var r = new OASISResult<ITransactionResponse>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS BurnTokenAsync not yet implemented");
            return r;
        }

        public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request) => BurnTokenAsync(request).Result;

        public async Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request)
        {
            var r = new OASISResult<ITransactionResponse>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS LockTokenAsync not yet implemented");
            return r;
        }

        public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => LockTokenAsync(request).Result;

        public async Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request)
        {
            var r = new OASISResult<ITransactionResponse>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS UnlockTokenAsync not yet implemented");
            return r;
        }

        public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => UnlockTokenAsync(request).Result;

        public async Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request)
        {
            var r = new OASISResult<double>();
            try
            {
                if (string.IsNullOrWhiteSpace(request?.WalletAddress)) { OASISErrorHandling.HandleError(ref r, "WalletAddress is required."); return r; }
                var address = request.WalletAddress.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? request.WalletAddress : "0x" + request.WalletAddress;
                using var response = await RestClient.GetAsync($"{_accessNodeRestUrl}/v1/accounts/{address}");
                var body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode) { OASISErrorHandling.HandleError(ref r, $"Flow access node returned {(int)response.StatusCode} for account {address}: {body}"); return r; }
                using var json = JsonDocument.Parse(body);
                // Flow reports the native balance as a UFix64 scaled by 1e8 in a decimal string.
                var raw = json.RootElement.GetProperty("balance").GetString();
                r.Result = (double)(decimal.Parse(raw, CultureInfo.InvariantCulture) / 100_000_000m);
                r.Message = "Native FLOW balance retrieved from the Flow access node REST API.";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error reading Flow balance: {ex.Message}", ex); }
            return r;
        }

        public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request) => GetBalanceAsync(request).Result;

        public async Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request)
        {
            var r = new OASISResult<IList<IWalletTransaction>>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS GetTransactionsAsync not yet implemented");
            return r;
        }

        public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request) => GetTransactionsAsync(request).Result;

        public async Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync()
        {
            var r = new OASISResult<IKeyPairAndWallet>();
            try
            {
                // Flow account keys are ECDSA P-256 (the default signatureAlgorithm of this provider); the public key
                // is the 64-byte X||Y hex that Flow's account creation expects. The on-chain address exists only once
                // the key is registered to an account, so WalletAddressLegacy is left empty.
                using var ecdsa = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
                var p = ecdsa.ExportParameters(true);
                r.Result = new KeyPairAndWallet { PrivateKey = Convert.ToHexString(p.D).ToLowerInvariant(), PublicKey = Convert.ToHexString(p.Q.X).ToLowerInvariant() + Convert.ToHexString(p.Q.Y).ToLowerInvariant() };
                r.Message = "Flow ECDSA_P256 key pair generated; register the public key on a Flow account to obtain an address.";
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error generating Flow key pair: {ex.Message}", ex); }
            return r;
        }

        public OASISResult<IKeyPairAndWallet> GenerateKeyPair() => GenerateKeyPairAsync().Result;

        public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
        {
            var r = new OASISResult<(string, string, string)>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS CreateAccountAsync not yet implemented");
            return r;
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
        {
            var r = new OASISResult<(string, string)>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS RestoreAccountAsync not yet implemented");
            return r;
        }

        public async Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
        {
            var r = new OASISResult<BridgeTransactionResponse>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS WithdrawAsync not yet implemented");
            return r;
        }

        public async Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
        {
            var r = new OASISResult<BridgeTransactionResponse>();
            OASISErrorHandling.HandleError(ref r, "FlowOASIS DepositAsync not yet implemented");
            return r;
        }

        public async Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default)
        {
            var r = new OASISResult<BridgeTransactionStatus>();
            try
            {
                using var response = await RestClient.GetAsync($"{_accessNodeRestUrl}/v1/transaction_results/{transactionHash}", token);
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound) { r.Result = BridgeTransactionStatus.NotFound; return r; }
                var body = await response.Content.ReadAsStringAsync(token);
                if (!response.IsSuccessStatusCode) { OASISErrorHandling.HandleError(ref r, $"Flow access node returned {(int)response.StatusCode}: {body}"); return r; }
                using var json = JsonDocument.Parse(body);
                var status = json.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null;
                var error = json.RootElement.TryGetProperty("error_message", out var e) ? e.GetString() : null;
                if (string.IsNullOrEmpty(status) || string.Equals(status, "Pending", StringComparison.OrdinalIgnoreCase) || string.Equals(status, "Unknown", StringComparison.OrdinalIgnoreCase))
                {
                    // The result endpoint reports unknown ids as Pending; the transaction endpoint answers 404 for them.
                    using var known = await RestClient.GetAsync($"{_accessNodeRestUrl}/v1/transactions/{transactionHash}", token);
                    if (known.StatusCode == System.Net.HttpStatusCode.NotFound) { r.Result = BridgeTransactionStatus.NotFound; return r; }
                }
                r.Result = string.Equals(status, "Expired", StringComparison.OrdinalIgnoreCase) ? BridgeTransactionStatus.Expired
                    : string.Equals(status, "Sealed", StringComparison.OrdinalIgnoreCase) ? (string.IsNullOrEmpty(error) ? BridgeTransactionStatus.Completed : BridgeTransactionStatus.Failed)
                    : BridgeTransactionStatus.Pending;
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref r, $"Error reading Flow transaction status: {ex.Message}", ex); }
            return r;
        }

    }
}

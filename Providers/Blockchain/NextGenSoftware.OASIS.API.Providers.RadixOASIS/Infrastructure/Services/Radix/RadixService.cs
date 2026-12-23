using System.Globalization;
using System.Net.Http;
using NBitcoin;
using RadixEngineToolkit;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Entities;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Entities.DTOs;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Entities.Enums;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Helpers;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Extensions;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Entities.DTOs.Oracle;
// TransactionBuilder may not be available in current RadixEngineToolkit version
// using TransactionBuilder = RadixEngineToolkit.TransactionBuilder;

namespace NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Services.Radix;

/// <summary>
/// Service for interacting with the Radix blockchain network.
/// Provides functionality to manage accounts, check balances, and execute transactions.
/// </summary>
public sealed class RadixService : IRadixService
{
    private readonly RadixOASISConfig _config;
    private readonly HttpClient _httpClient;
    private readonly string _network;
    private readonly Address _xrdAddress;

    public RadixService(RadixOASISConfig config, HttpClient httpClient)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

        if (config.NetworkId == (byte)RadixNetworkType.MainNet)
        {
            _network = RadixBridgeHelper.MainNet;
            _xrdAddress = new Address(RadixBridgeHelper.MainNetXrdAddress);
        }
        else
        {
            _network = RadixBridgeHelper.StokeNet;
            _xrdAddress = new Address(RadixBridgeHelper.StokeNetXrdAddress);
        }
    }

    /// <summary>
    /// Retrieves the balance of an account.
    /// </summary>
    public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string accountAddress, CancellationToken token = default)
    {
        var result = new OASISResult<decimal>();
        
        try
        {
            // HostUri is the Radix Gateway API (e.g. https://stokenet.radixdlt.com), which has no /core/* routes.
            // The previous Core API call, kept for reference:
            //var data = new { network = _network, account_address = accountAddress, resource_address = _xrdAddress.AddressString() };
            //var response = await HttpClientHelper.PostAsync<object, AccountFungibleResourceBalanceDto>(
            //    _httpClient, $"{_config.HostUri}/core/lts/state/account-fungible-resource-balance", data, token);
            //result.Result = decimal.Parse(response.Result.FungibleResourceBalance.Amount);

            var page = await GatewayPostAsync("/state/entity/page/fungibles",
                new System.Text.Json.Nodes.JsonObject { ["address"] = accountAddress }, token);
            var xrd = _xrdAddress.AddressString();
            var amount = (page?["items"] as System.Text.Json.Nodes.JsonArray)?
                .FirstOrDefault(item => (string?)item?["resource_address"] == xrd)?["amount"];

            // An account with no XRD (or not yet on ledger) has no entry: its balance is 0.
            result.Result = amount == null ? 0m : decimal.Parse((string)amount!, CultureInfo.InvariantCulture);
            result.IsError = false;
            
            return result;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<decimal>(ref result, 
                $"Error getting account balance: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Creates a new Radix account with a randomly generated seed phrase.
    /// </summary>
    public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(
        CancellationToken token = default)
    {
        var result = new OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>();
        
        try
        {
            token.ThrowIfCancellationRequested();
            
            Mnemonic mnemonic = new(Wordlist.English, WordCount.TwentyFour);
            using PrivateKey privateKey = RadixBridgeHelper.GetPrivateKey(mnemonic, _config.NetworkId);
            string publicKey = Convert.ToHexString(privateKey.PublicKeyBytes());

            result.Result = (publicKey, privateKey.RawHex(), mnemonic.ToString());
            result.IsError = false;
            
            return await Task.FromResult(result);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<(string, string, string)>(ref result,
                $"Error creating account: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Restores an account using a seed phrase.
    /// </summary>
    public async Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(
        string seedPhrase,
        CancellationToken token = default)
    {
        var result = new OASISResult<(string PublicKey, string PrivateKey)>();
        
        try
        {
            token.ThrowIfCancellationRequested();

            if (!SeedPhraseValidator.IsValidSeedPhrase(seedPhrase))
            {
                result.IsError = true;
                result.Message = "Invalid seed phrase format";
                return result;
            }

            Mnemonic mnemonic = new(seedPhrase);
            using PrivateKey privateKey = RadixBridgeHelper.GetPrivateKey(mnemonic, _config.NetworkId);
            string publicKey = Convert.ToHexString(privateKey.PublicKeyBytes());

            result.Result = (publicKey, privateKey.RawHex());
            result.IsError = false;
            
            return await Task.FromResult(result);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<(string, string)>(ref result,
                $"Error restoring account: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Retrieves the address of an account or identity based on the public key.
    /// </summary>
    public OASISResult<string> GetAddress(PublicKey publicKey, RadixAddressType addressType,
        RadixNetworkType networkType, CancellationToken token = default)
    {
        var result = new OASISResult<string>();
        
        try
        {
            token.ThrowIfCancellationRequested();
            byte network = (byte)networkType;

            Address address = addressType switch
            {
                RadixAddressType.Account =>
                    RadixEngineToolkitUniffiMethods.DerivePreallocatedAccountAddressFromPublicKey(publicKey, network),
                RadixAddressType.Identity =>
                    RadixEngineToolkitUniffiMethods.DerivePreallocatedIdentityAddressFromPublicKey(publicKey, network),
                _ => throw new ArgumentException($"Unsupported address type: {addressType}", nameof(addressType))
            };

            result.Result = address.AddressString();
            result.IsError = false;
            return result;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<string>(ref result,
                $"Error getting address: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Withdraws a specified amount from the sender's account to the configured bridge account.
    /// </summary>
    public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
        => TransferAsync(amount, senderAccountAddress, senderPrivateKey, _config.AccountAddress);

    /// <inheritdoc/>
    public async Task<OASISResult<BridgeTransactionResponse>> TransferAsync(decimal amount, string senderAccountAddress, string senderPrivateKey,
        string receiverAccountAddress)
    {
        PrivateKey? sender = null;
        try { sender = RadixBridgeHelper.GetPrivateKeyFromHex(senderPrivateKey); }
        catch (Exception) { /* Refused below. The cause is not reported because it can describe the key. */ }

        using (sender)
        {
            if (sender == null || RadixBridgeHelper.AccountAddress(sender, _config.NetworkId) != senderAccountAddress)
                return NotSubmitted("The private key does not control the sender's Radix account.");

            if (senderAccountAddress == receiverAccountAddress)
                return NotSubmitted("The sender and the receiver are the same Radix account.");

            return await ExecuteTransactionAsync(sender, receiverAccountAddress, amount);
        }
    }

    private static OASISResult<BridgeTransactionResponse> NotSubmitted(string reason)
    {
        var message = $"{reason} Nothing was submitted.";
        return new OASISResult<BridgeTransactionResponse>
        {
            IsError = true, ErrorCount = 1, Message = message,
            Result = new BridgeTransactionResponse(string.Empty, null, false, message, BridgeTransactionStatus.Canceled)
        };
    }

    /// <summary>
    /// Deposits a specified amount to an account.
    /// </summary>
    public async Task<OASISResult<BridgeTransactionResponse>> DepositAsync(
        decimal amount,
        string receiverAccountAddress)
    {
        var result = new OASISResult<BridgeTransactionResponse>();
        
        try
        {
            if (receiverAccountAddress == _config.AccountAddress)
            {
                result.IsError = true;
                result.Message = "Cannot deposit to the same account (self-transaction not allowed)";
                return result;
            }

            return await ExecuteTransactionAsync(
                RadixBridgeHelper.GetPrivateKeyFromHex(_config.PrivateKey),
                receiverAccountAddress,
                amount);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<BridgeTransactionResponse>(ref result,
                $"Error during deposit: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Executes a transaction (withdrawal or deposit) by building and submitting the transaction manifest.
    /// </summary>
    private async Task<OASISResult<BridgeTransactionResponse>> ExecuteTransactionAsync(
        PrivateKey sender,
        string receiver,
        decimal amount)
    {
        var result = new OASISResult<BridgeTransactionResponse>();
        const int fee = 10;
        
        if (amount <= 0)
            return NotSubmitted("The amount must be greater than zero.");

        try
        {
            Address senderAddress = RadixEngineToolkitUniffiMethods.DerivePreallocatedAccountAddressFromPublicKey(
                sender.PublicKey(), _config.NetworkId);
            Address receiverAddress = new(receiver);

            // Check balance
            var balanceResult = await GetAccountBalanceAsync(senderAddress.AddressString());
            if (balanceResult.IsError)
            {
                result.IsError = true;
                result.Message = balanceResult.Message;
                return result;
            }

            if (amount + fee >= balanceResult.Result)
            {
                result.IsError = true;
                result.Message = "Insufficient funds to cover amount and fee";
                result.Result = new BridgeTransactionResponse(
                    string.Empty,
                    null,
                    false,
                    "Insufficient funds",
                    BridgeTransactionStatus.InsufficientFunds);
                return result;
            }

            // Format amount
            decimal roundedAmount = Math.Round(amount, 18, MidpointRounding.AwayFromZero);
            string formattedAmount = roundedAmount.ToString("F18", CultureInfo.InvariantCulture)
                .TrimEnd('0').TrimEnd('.');

            // Build the V1 transaction manifest: lock fee + withdraw from sender, deposit to receiver
            using TransactionManifestV1 manifest = new ManifestV1Builder()
                .AccountLockFeeAndWithdraw(
                    senderAddress,
                    new RadixEngineToolkit.Decimal(fee.ToString()),
                    _xrdAddress,
                    new RadixEngineToolkit.Decimal(formattedAmount))
                .TakeFromWorktop(
                    _xrdAddress,
                    new RadixEngineToolkit.Decimal(formattedAmount),
                    new ManifestBuilderBucket("xrdBucket"))
                .AccountTryDepositBatchOrAbort(
                    receiverAddress,
                    new[] { new ManifestBuilderBucket("xrdBucket") },
                    null)
                .Build(_config.NetworkId);

            manifest.StaticallyValidate(_config.NetworkId);

            // Get current epoch for transaction header window
            var metadata = await _httpClient.GetConstructionMetadataAsync(_config);
            if (metadata == null)
                return NotSubmitted("The Radix Gateway did not report the current epoch.");
            ulong currentEpoch = metadata.CurrentEpoch;

            // Build the signed + notarized transaction (notaryIsSignatory = true means no extra signatures needed)
            var header = new TransactionHeaderV1(
                networkId: _config.NetworkId,
                startEpochInclusive: currentEpoch,
                endEpochExclusive: currentEpoch + 50,
                nonce: RadixBridgeHelper.RandomNonce(),
                notaryPublicKey: sender.PublicKey(),
                notaryIsSignatory: true,
                tipPercentage: 0);

            using IntentV1 intent = new(header, manifest, new MessageV1.None());
            using SignedTransactionIntentV1 signedIntent = new(intent, Array.Empty<SignatureWithPublicKeyV1>());
            var notarySignature = sender.SignToSignature(signedIntent.SignedIntentHash().AsHash());
            using NotarizedTransactionV1 notarizedTransaction = new(signedIntent, notarySignature);

            notarizedTransaction.StaticallyValidate(_config.NetworkId);

            var payloadHex = Convert.ToHexString(notarizedTransaction.ToPayloadBytes()).ToLowerInvariant();
            var submitData = new
            {
                network = _network,
                notarized_transaction_hex = payloadHex,
                force_recalculate = true
            };

            // Gateway API submit (the Gateway doesn't serve the Core API /core/lts/transaction/submit). Previous call:
            //var response = await HttpClientHelper.PostAsync<object, TransactionSubmitResponse>(
            //    _httpClient, $"{_config.HostUri}/core/lts/transaction/submit", submitData);
            var transactionHash = notarizedTransaction.IntentHash().AsStr();
            try
            {
                await GatewayPostAsync("/transaction/submit",
                    new System.Text.Json.Nodes.JsonObject { ["notarized_transaction_hex"] = payloadHex });
                result.Result = new BridgeTransactionResponse(transactionHash, transactionHash, true, null, BridgeTransactionStatus.Pending);
            }
            catch (Exception submitError)
            {
                // The signed transaction left this process, so the ledger can still commit it until its epoch window closes.
                OASISErrorHandling.HandleError<BridgeTransactionResponse>(ref result,
                    $"The Radix Gateway did not confirm that it accepted transaction {transactionHash}, so its outcome is not known. " +
                    $"Check its status before sending again. {submitError.Message}", submitError);
                result.Result = new BridgeTransactionResponse(transactionHash, null, false, result.Message, BridgeTransactionStatus.Pending);
            }
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<BridgeTransactionResponse>(ref result,
                $"Error executing transaction: {ex.Message}", ex);
        }
        return result;
    }

    /// <summary>
    /// Retrieves the status of a submitted transaction.
    /// </summary>
    public async Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(
        string transactionHash,
        CancellationToken token = default)
    {
        var result = new OASISResult<BridgeTransactionStatus>();
        
        try
        {
            // Gateway API status (the Gateway doesn't serve the Core API /core/transaction/status). Previous call:
            //var response = await HttpClientHelper.PostAsync<object, TransactionStatusResponse>(_httpClient,
            //    $"{_config.HostUri}/core/transaction/status", new { network = _network, intent_hash = transactionHash }, token);
            var status = await GatewayPostAsync("/transaction/status",
                new System.Text.Json.Nodes.JsonObject { ["intent_hash"] = transactionHash }, token);

            result.Result = (string?)status?["intent_status"] switch
            {
                "CommittedSuccess" => BridgeTransactionStatus.Completed,
                "CommittedFailure" => BridgeTransactionStatus.Canceled,
                "PermanentlyRejected" => BridgeTransactionStatus.Canceled,
                "LikelyButNotCertainRejection" => BridgeTransactionStatus.Pending,
                "Pending" => BridgeTransactionStatus.Pending,
                "CommitPendingOutcomeUnknown" => BridgeTransactionStatus.Pending,
                _ => BridgeTransactionStatus.NotFound
            };
            
            result.IsError = false;
            return result;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<BridgeTransactionStatus>(ref result, $"Error getting transaction status: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>POSTs JSON to the Radix Gateway API (snake_case bodies, unlike HttpClientHelper's camelCase).</summary>
    private async Task<System.Text.Json.Nodes.JsonNode?> GatewayPostAsync(string path, System.Text.Json.Nodes.JsonNode body,
        CancellationToken token = default)
    {
        using var content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync($"{_config.HostUri.TrimEnd('/')}{path}", content, token);
        var text = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Radix Gateway {path} returned {(int)response.StatusCode}: {text}");
        return System.Text.Json.Nodes.JsonNode.Parse(text);
    }

    #region Oracle Methods

    /// <summary>
    /// Gets the current chain state (epoch, network info, health)
    /// </summary>
    public async Task<OASISResult<Infrastructure.Entities.DTOs.Oracle.RadixChainState>> GetChainStateAsync(CancellationToken token = default)
    {
        var result = new OASISResult<Infrastructure.Entities.DTOs.Oracle.RadixChainState>();
        
        try
        {
            // Get construction metadata which contains current epoch
            var metadata = await _httpClient.GetConstructionMetadataAsync(_config);
            
            if (metadata == null)
            {
                result.IsError = true;
                result.Message = "Failed to get chain state";
                return result;
            }

            result.Result = new Infrastructure.Entities.DTOs.Oracle.RadixChainState
            {
                ChainName = "Radix",
                CurrentEpoch = metadata.CurrentEpoch,
                NetworkId = _config.NetworkId.ToString(),
                NetworkName = _config.NetworkId == (byte)Infrastructure.Entities.Enums.RadixNetworkType.MainNet ? "MainNet" : "StokeNet",
                IsHealthy = true,
                LastBlockTime = DateTime.UtcNow
            };
            
            result.IsError = false;
            return result;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<Infrastructure.Entities.DTOs.Oracle.RadixChainState>(ref result,
                $"Error getting chain state: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Gets the latest epoch (Radix equivalent of block height)
    /// </summary>
    public async Task<OASISResult<ulong>> GetLatestEpochAsync(CancellationToken token = default)
    {
        var result = new OASISResult<ulong>();
        
        try
        {
            var metadata = await _httpClient.GetConstructionMetadataAsync(_config);
            
            if (metadata == null)
            {
                result.IsError = true;
                result.Message = "Failed to get latest epoch";
                return result;
            }

            result.Result = metadata.CurrentEpoch;
            result.IsError = false;
            return result;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<ulong>(ref result,
                $"Error getting latest epoch: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Gets detailed transaction information
    /// </summary>
    public async Task<OASISResult<Infrastructure.Entities.DTOs.Oracle.RadixTransactionDetails>> GetTransactionDetailsAsync(
        string intentHash,
        CancellationToken token = default)
    {
        var result = new OASISResult<Infrastructure.Entities.DTOs.Oracle.RadixTransactionDetails>();
        
        try
        {
            var statusResult = await GetTransactionStatusAsync(intentHash, token);
            
            if (statusResult.IsError)
            {
                result.IsError = true;
                result.Message = statusResult.Message;
                return result;
            }

            // Get chain state for epoch info
            var chainStateResult = await GetChainStateAsync(token);
            
            result.Result = new Infrastructure.Entities.DTOs.Oracle.RadixTransactionDetails
            {
                IntentHash = intentHash,
                TransactionHash = intentHash, // In Radix, intent hash is the transaction identifier
                Status = statusResult.Result.ToString(),
                Timestamp = DateTime.UtcNow,
                Epoch = chainStateResult.Result?.CurrentEpoch ?? 0,
                TokenSymbol = "XRD"
            };
            
            result.IsError = false;
            return result;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<Infrastructure.Entities.DTOs.Oracle.RadixTransactionDetails>(ref result,
                $"Error getting transaction details: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Verifies a transaction's validity
    /// </summary>
    public async Task<OASISResult<bool>> VerifyTransactionAsync(
        string intentHash,
        CancellationToken token = default)
    {
        var result = new OASISResult<bool>();
        
        try
        {
            var statusResult = await GetTransactionStatusAsync(intentHash, token);
            
            if (statusResult.IsError)
            {
                result.Result = false;
                result.IsError = false; // Not an error, just not found
                return result;
            }

            // Transaction is verified if it's completed
            result.Result = statusResult.Result == BridgeTransactionStatus.Completed;
            result.IsError = false;
            return result;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<bool>(ref result,
                $"Error verifying transaction: {ex.Message}", ex);
            return result;
        }
    }

    /// <summary>
    /// Gets XRD price feed from CoinGecko API
    /// </summary>
    public async Task<OASISResult<Infrastructure.Entities.DTOs.Oracle.RadixPriceFeed>> GetXrdPriceAsync(
        string currency = "USD",
        CancellationToken token = default)
    {
        var result = new OASISResult<Infrastructure.Entities.DTOs.Oracle.RadixPriceFeed>();
        
        try
        {
            token.ThrowIfCancellationRequested();

            var vs = (currency ?? "USD").Trim().ToLowerInvariant();

            // CoinGecko IDs observed for Radix over time; try a few to be robust.
            var idsToTry = new[] { "radix", "radix-protocol" };

            decimal? price = null;
            string usedId = null;

            using (var http = new System.Net.Http.HttpClient())
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("OASIS-RadixOASIS/1.0");

                foreach (var id in idsToTry)
                {
                    var url = $"https://api.coingecko.com/api/v3/simple/price?ids={Uri.EscapeDataString(id)}&vs_currencies={Uri.EscapeDataString(vs)}";
                    using var resp = await http.GetAsync(url, token);
                    if (!resp.IsSuccessStatusCode)
                        continue;

                    var json = await resp.Content.ReadAsStringAsync(token);
                    using var doc = System.Text.Json.JsonDocument.Parse(json);

                    if (doc.RootElement.TryGetProperty(id, out var idEl) &&
                        idEl.TryGetProperty(vs, out var priceEl) &&
                        priceEl.ValueKind == System.Text.Json.JsonValueKind.Number &&
                        priceEl.TryGetDecimal(out var p))
                    {
                        price = p;
                        usedId = id;
                        break;
                    }
                }
            }

            if (price == null)
            {
                OASISErrorHandling.HandleError(ref result, "Unable to retrieve XRD price from CoinGecko.");
                return result;
            }

            result.Result = new Infrastructure.Entities.DTOs.Oracle.RadixPriceFeed
            {
                TokenSymbol = "XRD",
                Currency = currency,
                Price = price.Value,
                Timestamp = DateTime.UtcNow,
                Source = $"CoinGecko:{usedId}",
                Confidence = 0.9m
            };

            result.IsError = false;
            result.Message = "XRD price retrieved successfully from CoinGecko.";
            return result;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError<Infrastructure.Entities.DTOs.Oracle.RadixPriceFeed>(ref result,
                $"Error getting XRD price: {ex.Message}", ex);
            return result;
        }
    }

    #endregion
}


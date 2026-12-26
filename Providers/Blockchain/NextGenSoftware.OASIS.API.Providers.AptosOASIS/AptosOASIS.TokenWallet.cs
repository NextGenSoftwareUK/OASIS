using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Aptos;
using NBitcoin;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using KeyPairAndWallet = NextGenSoftware.Utilities.KeyHelper.KeyPairAndWallet;
using OasisTransactionResponse = NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses.TransactionResponse;

namespace NextGenSoftware.OASIS.API.Providers.AptosOASIS;

public partial class AptosOASIS
{
    private const string TokenRecordType = "token";
    private sealed class AptosTokenState
    {
        public string Symbol { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public decimal Supply { get; set; }
        /// <summary>Set only by earlier releases, which froze a token for every holder. Nothing sets it now: Aptos has no
        /// id-bound escrow, so a lock is refused. A token already frozen stays frozen; releasing it needs the issuer's
        /// explicit key, which no request carries.</summary>
        public bool Locked { get; set; }
        public Dictionary<string, decimal> Balances { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> MetaData { get; set; } = new();
    }

    internal const string EscrowCapabilityRequiredErrorCode = "OASIS_ESCROW_CAPABILITY_REQUIRED";
    internal const string OwnershipNotProvenErrorCode = "WALLET_OWNERSHIP_NOT_PROVEN";
    internal const string AddressInvalidErrorCode = "APTOS_ADDRESS_INVALID";
    internal const string TransactionHashInvalidErrorCode = "APTOS_TRANSACTION_HASH_INVALID";

    private static OASISResult<ITransactionResponse> TxError(string message, Exception ex = null) => new() { IsError = true, Message = message, Exception = ex };
    private static OASISResult<ITransactionResponse> TxRefused(string errorCode, string message, Exception ex = null) =>
        new() { IsError = true, ErrorCode = errorCode, Message = message, Exception = ex };
    private static OASISResult<ITransactionResponse> TxOk(string hash, string message) => new(new OasisTransactionResponse { TransactionResult = hash }) { Message = message };
    private static string NormalizeAddress(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var normalized = value.Trim().ToLowerInvariant();
        if (normalized.StartsWith("0x", StringComparison.Ordinal))
            normalized = normalized[2..];
        normalized = normalized.TrimStart('0');
        return $"0x{(normalized.Length == 0 ? "0" : normalized)}";
    }

    /// <summary>The canonical 32-byte form of an account address written as 0x and 1 to 64 hex digits, checked by the
    /// provider's one address validator; null for anything else.</summary>
    internal static string CanonicalAccountAddress(string value)
    {
        if (value == null || value.Length is < 3 or > 66 || !value.StartsWith("0x", StringComparison.Ordinal))
            return null;
        try { return AptosPublicAccountMetadataSource.ValidateAddress("0x" + value[2..].ToLowerInvariant().PadLeft(64, '0')); }
        catch (ArgumentException) { return null; }
    }

    /// <summary>Builds the signer from the request's own private key and proves it controls the named wallet. The
    /// configured account's key is never a substitute: an operation on someone's asset is signed with their key.</summary>
    private static OASISResult<Ed25519Account> ProveOwnerKey(string privateKey, string walletAddress, string operation)
    {
        if (string.IsNullOrWhiteSpace(privateKey))
            return OwnershipNotProven<Ed25519Account>($"An Aptos {operation} must be signed with the holder's private key (OwnerPrivateKey).");
        Ed25519Account signer;
        try { signer = new Ed25519Account(new Ed25519PrivateKey(privateKey, strict: false)); }
        catch (Exception ex) { return OwnershipNotProven<Ed25519Account>("OwnerPrivateKey is not a valid Aptos private key.", ex); }
        if (!string.IsNullOrWhiteSpace(walletAddress) && NormalizeAddress(walletAddress) != NormalizeAddress(signer.Address.ToString()))
            return OwnershipNotProven<Ed25519Account>($"OwnerPrivateKey does not control the wallet named for this {operation}.");
        return new OASISResult<Ed25519Account>(signer);
    }

    private static OASISResult<T> OwnershipNotProven<T>(string message, Exception ex = null) =>
        new() { IsError = true, ErrorCode = OwnershipNotProvenErrorCode, Message = message, Exception = ex };

    private static string NormalizePublicKey(string value)
    {
        var key = (value ?? string.Empty).Trim().ToLowerInvariant();
        return key.StartsWith("0x", StringComparison.Ordinal) ? key[2..] : key;
    }

    public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) => SendTokenAsync(request).Result;
    public async Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request)
    {
        try
        {
            if (!_isActivated) return TxError("Aptos provider is not activated.");
            if (request.Amount <= 0 || string.IsNullOrWhiteSpace(request.ToWalletAddress)) return TxError("A positive amount and destination address are required.");
            // A requested send is signed only by the key the request supplies. The configured account never signs one:
            // it would pay from the platform's own funds for whoever named its public address as the sender.
            var signer = ProveOwnerKey(request.OwnerPrivateKey, request.FromWalletAddress, "send");
            if (signer.IsError) return TxRefused(signer.ErrorCode, signer.Message, signer.Exception);
            return await TransferAsync(signer.Result, request.ToWalletAddress, request.Amount, request.FromTokenAddress);
        }
        catch (Exception ex) { return TxError($"Error sending Aptos token: {ex.Message}", ex); }
    }

    /// <summary>Moves APT, or a custom OASIS token, from <paramref name="signer"/>'s address.</summary>
    private async Task<OASISResult<ITransactionResponse>> TransferAsync(Ed25519Account signer, string toWalletAddress,
        decimal amount, string tokenAddress)
    {
        // Every transfer pays an account address, checked before any request: a custom-token credit to anything else
        // would debit the sender for a balance no key could ever spend.
        if (CanonicalAccountAddress(toWalletAddress) == null)
            return TxRefused(AddressInvalidErrorCode, "ToWalletAddress must be an Aptos account address: 0x and 1 to 64 hex digits.");
        if (string.IsNullOrWhiteSpace(tokenAddress) || tokenAddress == "0x1::aptos_coin::AptosCoin")
        {
            var octas = checked((ulong)decimal.Round(amount * 100_000_000m, 0, MidpointRounding.AwayFromZero));
            var hash = await ExecuteEntryFunctionAsync(signer, "0x1::aptos_account::transfer", Array.Empty<object>(), toWalletAddress, octas);
            return TxOk(hash, "APT transferred by an Aptos SDK signed transaction.");
        }

        // The custom-token ledger is OASIS Move storage that the configured account maintains. The signer's key has
        // proved it controls the sender address, so only that address is debited.
        EnsureTransactionAccount();
        var state = await GetRecordAsync<AptosTokenState>(TokenRecordType, tokenAddress);
        if (state == null) return TxError($"Custom Aptos token '{tokenAddress}' was not found.");
        if (state.Locked) return TxError($"Custom Aptos token '{state.Symbol}' is locked.");
        var sender = NormalizeAddress(signer.Address.ToString()); var receiver = NormalizeAddress(toWalletAddress);
        state.Balances.TryGetValue(sender, out var senderBalance);
        if (senderBalance < amount) return TxError("Insufficient custom token balance.");
        state.Balances[sender] = senderBalance - amount;
        state.Balances.TryGetValue(receiver, out var receiverBalance); state.Balances[receiver] = receiverBalance + amount;
        var customHash = await UpsertRecordWithHashAsync(TokenRecordType, state.Symbol, state);
        return TxOk(customHash, "Custom OASIS token transferred in Aptos Move storage.");
    }

    public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) => MintTokenAsync(request).Result;
    public async Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.Symbol) || request.Amount <= 0) return TxError("Token symbol and positive amount are required.");
            if (await HasRecordAsync(TokenRecordType, request.Symbol)) return TxError($"Token '{request.Symbol}' already exists.");
            var state = new AptosTokenState { Symbol = request.Symbol, Title = request.Title, Description = request.Description, Supply = request.Amount, MetaData = request.MetaData ?? new() };
            state.Balances[NormalizeAddress(_account.Address.ToString())] = request.Amount;
            var hash = await UpsertRecordWithHashAsync(TokenRecordType, state.Symbol, state);
            return TxOk(hash, $"Custom OASIS token '{state.Symbol}' minted in Aptos Move storage.");
        }
        catch (Exception ex) { return TxError($"Error minting Aptos token: {ex.Message}", ex); }
    }

    public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request) => BurnTokenAsync(request).Result;
    public async Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(request);
            if (request.Amount <= 0) throw new ArgumentOutOfRangeException(nameof(request.Amount));
            if (string.IsNullOrWhiteSpace(request.TokenAddress)) throw new ArgumentException("Token identity is required.");
            if (!string.IsNullOrWhiteSpace(request.OwnerSeedPhrase))
                throw new ArgumentException("Recover an Aptos signing key explicitly before burning.");
            // A burn debits only the wallet whose own key is in the request, never the configured account's balance.
            var signer = ProveOwnerKey(request.OwnerPrivateKey, request.FromWalletAddress, "burn");
            if (signer.IsError) return TxRefused(signer.ErrorCode, signer.Message, signer.Exception);
            if (!string.IsNullOrWhiteSpace(request.OwnerPublicKey)
                && NormalizePublicKey(request.OwnerPublicKey) != NormalizePublicKey(signer.Result.PublicKey.ToString()))
                return TxRefused(OwnershipNotProvenErrorCode, "OwnerPublicKey does not belong to OwnerPrivateKey.");
            EnsureTransactionAccount();
            var state = await GetRecordAsync<AptosTokenState>(TokenRecordType, request.TokenAddress);
            if (state == null) return TxError("The requested custom token does not exist.");
            if (state.Locked) return TxError("The custom token is locked.");
            var holder = NormalizeAddress(signer.Result.Address.ToString());
            state.Balances.TryGetValue(holder, out var balance);
            if (balance < request.Amount || state.Supply < request.Amount) return TxError("Insufficient token balance or supply.");
            state.Balances[holder] = balance - request.Amount;
            state.Supply -= request.Amount;
            var hash = await UpsertRecordWithHashAsync(TokenRecordType, request.TokenAddress, state);
            return TxOk(hash, "Requested custom-token amount burned; other holder balances retained.");
        }
        catch (Exception ex) { return TxError($"Error burning Aptos token: {ex.Message}", ex); }
    }

    public async Task<OASISResult<decimal>> GetCustomTokenBalanceAsync(string symbol, string walletAddress)
    {
        try
        {
            var state = await GetRecordAsync<AptosTokenState>(TokenRecordType, symbol);
            if (state == null)
                return new OASISResult<decimal> { IsError = true, Message = $"Custom Aptos token '{symbol}' was not found." };

            state.Balances.TryGetValue(NormalizeAddress(walletAddress), out var balance);
            return new OASISResult<decimal>(balance)
            {
                Message = $"Custom Aptos token '{symbol}' balance retrieved from signed Move storage."
            };
        }
        catch (Exception ex)
        {
            return new OASISResult<decimal> { IsError = true, Message = ex.Message, Exception = ex };
        }
    }

    /// <summary>A lock must be undoable by its owner through its lock id. Aptos has no id-bound token escrow, so it
    /// cannot lock or unlock tokens; nothing is read or submitted.</summary>
    private static OASISResult<T> EscrowCapabilityRequired<T>(string operation) => new()
    {
        IsError = true, ErrorCode = EscrowCapabilityRequiredErrorCode,
        Message = $"The Aptos provider does not support id-bound escrow, so it cannot {operation}; no transaction was submitted.",
        Exception = new NotSupportedException("Aptos has no id-bound escrow; a lock must be recoverable by its lock id.")
    };
    public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => EscrowCapabilityRequired<ITransactionResponse>("lock tokens");
    public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) => Task.FromResult(LockToken(request));
    public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => EscrowCapabilityRequired<ITransactionResponse>("unlock tokens");
    public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) => Task.FromResult(UnlockToken(request));

    public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request) => GetBalanceAsync(request).Result;
    public async Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request)
    {
        try { return new(await GetNativeAptBalanceOctasAsync(request.WalletAddress) / 100_000_000d) { Message = "Native APT balance retrieved through the Aptos SDK." }; }
        catch (Exception ex) { return new() { IsError = true, Message = ex.Message, Exception = ex }; }
    }

    public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request) => GetTransactionsAsync(request).Result;
    public async Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request)
    {
        var result = new OASISResult<IList<IWalletTransaction>>();
        var address = CanonicalAccountAddress(request?.WalletAddress);
        if (address == null)
            return new() { IsError = true, ErrorCode = AddressInvalidErrorCode, Message = "WalletAddress must be an Aptos account address: 0x and 1 to 64 hex digits." };
        try
        {
            using var response = await _httpClient.GetAsync($"/v1/accounts/{Uri.EscapeDataString(address)}/transactions?limit=100"); response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()); var list = new List<IWalletTransaction>();
            foreach (var tx in json.RootElement.EnumerateArray())
            {
                var hash = tx.TryGetProperty("hash", out var h) ? h.GetString() : tx.GetRawText();
                list.Add(new WalletTransaction { TransactionId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(hash)).Take(16).ToArray()), FromWalletAddress = tx.TryGetProperty("sender", out var s) ? s.GetString() : "", Description = $"Aptos transaction: {hash}" });
            }
            result.Result = list; result.Message = $"Retrieved {list.Count} Aptos transactions.";
        }
        catch (Exception ex) { result.IsError = true; result.Message = ex.Message; result.Exception = ex; }
        return result;
    }

    public OASISResult<IKeyPairAndWallet> GenerateKeyPair() => GenerateKeyPairAsync().Result;
    public Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync()
    {
        var account = Ed25519Account.Generate();
        return Task.FromResult(new OASISResult<IKeyPairAndWallet>(new KeyPairAndWallet { PrivateKey = account.PrivateKey.ToAIP80String(), PublicKey = account.PublicKey.ToString(), WalletAddressLegacy = account.Address.ToString() }) { Message = "Aptos SDK key pair generated." });
    }
    public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string address, CancellationToken token = default) => new(await GetNativeAptBalanceOctasAsync(address) / 100_000_000m);
    public Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
    {
        var mnemonic = new Mnemonic(Wordlist.English, WordCount.Twelve); var account = Ed25519Account.FromDerivationPath("m/44'/637'/0'/0'/0'", mnemonic.ToString());
        return Task.FromResult(new OASISResult<(string, string, string)>((account.PublicKey.ToString(), account.PrivateKey.ToAIP80String(), mnemonic.ToString())));
    }
    public Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
    {
        try { var account = seedPhrase.Contains(' ') ? Ed25519Account.FromDerivationPath("m/44'/637'/0'/0'/0'", seedPhrase) : new Ed25519Account(new Ed25519PrivateKey(seedPhrase, false)); return Task.FromResult(new OASISResult<(string, string)>((account.PublicKey.ToString(), account.PrivateKey.ToAIP80String()))); }
        catch (Exception ex) { return Task.FromResult(new OASISResult<(string, string)> { IsError = true, Message = ex.Message, Exception = ex }); }
    }
}

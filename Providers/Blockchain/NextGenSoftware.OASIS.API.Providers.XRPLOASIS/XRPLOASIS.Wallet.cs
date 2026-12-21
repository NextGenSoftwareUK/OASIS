using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.XRPLOASIS;

/// <summary>
/// Native XRP wallet operations. Private keys are 32-byte Ed25519 keys (hex); seed phrases are XRPL Ed25519 family seeds
/// (sEd...). Deposits are paid from, and withdrawals into, the configured storage account.
/// </summary>
public sealed partial class XRPLOASIS
{
    private const decimal DropsPerXrp = 1_000_000m;

    private XrplLedgerKeyValueBackend Ledger => (Backend as AddressedBackend)?.Ledger
        ?? throw new InvalidOperationException("XRPL wallet operations require an explicit RPC endpoint and keys (use the configured constructor).");

    private static async Task<OASISResult<T>> RunAsync<T>(string operation, Func<Task<T>> body)
    {
        var result = new OASISResult<T>();
        try
        {
            result.Result = await body();
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"XRPLOASIS {operation} failed: {ex.Message}", ex);
        }
        return result;
    }

    private static ulong Drops(decimal xrp)
    {
        var drops = xrp * DropsPerXrp;
        if (drops <= 0 || drops != decimal.Truncate(drops))
            throw new ArgumentException("The XRP amount must be positive with at most 6 decimal places.");
        return (ulong)drops;
    }

    public OASISResult<IKeyPairAndWallet> GenerateKeyPair() => GenerateKeyPairAsync().GetAwaiter().GetResult();

    public Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync() => RunAsync<IKeyPairAndWallet>(nameof(GenerateKeyPairAsync), () =>
    {
        var privateKey = XrplEd25519Signer.PrivateKeyFromSeed(XrplEd25519Signer.NewSeed());
        var signer = new XrplEd25519Signer(privateKey);
        return Task.FromResult<IKeyPairAndWallet>(new KeyHelper.KeyPairAndWallet
        {
            PrivateKey = privateKey,
            PublicKey = Convert.ToHexString(signer.SigningPublicKey),
            WalletAddressLegacy = signer.Address
        });
    });

    /// <summary>PublicKey is the classic address, as the other chain providers return it.</summary>
    public Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default) =>
        RunAsync(nameof(CreateAccountAsync), () =>
        {
            var seed = XrplEd25519Signer.NewSeed();
            var privateKey = XrplEd25519Signer.PrivateKeyFromSeed(seed);
            return Task.FromResult((new XrplEd25519Signer(privateKey).Address, privateKey, seed));
        });

    public Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default) =>
        RunAsync(nameof(RestoreAccountAsync), () =>
        {
            var privateKey = XrplEd25519Signer.PrivateKeyFromSeed(seedPhrase);
            return Task.FromResult((new XrplEd25519Signer(privateKey).Address, privateKey));
        });

    public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request) => GetBalanceAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request) => RunAsync(nameof(GetBalanceAsync), async () =>
        (double)(await Ledger.BalanceDropsAsync(request.WalletAddress, default) / DropsPerXrp));

    public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request) => GetTransactionsAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request) =>
        RunAsync<IList<IWalletTransaction>>(nameof(GetTransactionsAsync), async () =>
            (await Ledger.PaymentsAsync(request.WalletAddress, default)).Select(payment => (IWalletTransaction)new WalletTransaction
            {
                TransactionId = new Guid(Convert.FromHexString(payment.Hash).AsSpan(0, 16)),
                FromWalletAddress = payment.From,
                ToWalletAddress = payment.To,
                Amount = (double)(payment.Drops / DropsPerXrp),
                Description = payment.Hash,
                CreatedDate = payment.Date,
                TransactionType = payment.To == request.WalletAddress ? TransactionType.Credit : TransactionType.Debit,
                TransactionCategory = TransactionCategory.Other
            }).ToList());

    public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) => SendTokenAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request) =>
        RunAsync<ITransactionResponse>(nameof(SendTokenAsync), async () =>
        {
            if (!string.IsNullOrWhiteSpace(request.FromTokenAddress))
                throw new ArgumentException("Only native XRP can be sent: leave FromTokenAddress empty.");
            var privateKey = !string.IsNullOrWhiteSpace(request.OwnerPrivateKey)
                ? request.OwnerPrivateKey
                : XrplEd25519Signer.PrivateKeyFromSeed(request.OwnerSeedPhrase);
            var sender = Sender(privateKey, request.FromWalletAddress);
            var hash = await Ledger.PayAsync(sender, request.ToWalletAddress, Drops(request.Amount), request.MemoText, default);
            return new TransactionResponse { TransactionResult = hash };
        });

    public Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress) =>
        RunAsync(nameof(DepositAsync), async () => Completed(await Ledger.PayAsync(Ledger.StorageSigner, receiverAccountAddress, Drops(amount), null, default)));

    public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey) =>
        RunAsync(nameof(WithdrawAsync), async () => Completed(await Ledger.PayAsync(Sender(senderPrivateKey, senderAccountAddress),
            Ledger.StorageSigner.Address, Drops(amount), null, default)));

    public Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default) =>
        RunAsync(nameof(GetTransactionStatusAsync), async () => await Ledger.TransactionResultAsync(transactionHash, token) switch
        {
            null => BridgeTransactionStatus.NotFound,
            "" => BridgeTransactionStatus.Pending,
            "tesSUCCESS" => BridgeTransactionStatus.Completed,
            _ => BridgeTransactionStatus.Failed
        });

    private static XrplEd25519Signer Sender(string privateKey, string expectedAddress)
    {
        var sender = new XrplEd25519Signer(privateKey);
        if (!string.IsNullOrWhiteSpace(expectedAddress) && sender.Address != expectedAddress)
            throw new ArgumentException("The private key does not belong to the sending address.");
        return sender;
    }

    private static BridgeTransactionResponse Completed(string hash) =>
        new() { TransactionId = hash, IsSuccessful = true, Status = BridgeTransactionStatus.Completed };
}

using System;
using System.Threading;
using System.Threading.Tasks;
using NBitcoin.RPC;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Common;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Requests;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Responses;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.Models;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Services.Solana;
using NextGenSoftware.OASIS.Common;
using Solnet.Wallet;
using Solnet.Wallet.Bip39;
using Solnet.Programs;
using Solnet.Rpc;
using Solnet.Rpc.Builders;
using Solnet.Rpc.Models;
using Solnet.Rpc.Utilities;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.API.Core.Helpers;
using Newtonsoft.Json;
using NextGenSoftware.Utilities.ExtentionMethods;
using System.Linq;
using System.IO;
using System.Text;
using static Solnet.Programs.TokenProgram;
using static Solnet.Programs.AssociatedTokenAccountProgram;
using static Solnet.Programs.SystemProgram;
using static Solnet.Programs.MemoProgram;
using static NextGenSoftware.Utilities.KeyHelper;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;

public partial class SolanaOASIS
{
    /// <summary>Error code when an operation needs an escrow program that records each lock and Solana has none reviewed.</summary>
    internal const string EscrowCapabilityRequiredErrorCode = "OASIS_ESCROW_CAPABILITY_REQUIRED";

    // Solana has no reviewed escrow program. A lock must be recorded on chain with its owner and exact amount, and an unlock must
    // release only that lock, so these refuse before the provider is activated or anything is read, signed or sent.
    private static OASISResult<T> EscrowCapabilityRequired<T>(string operation) => new()
    {
        IsError = true, ErrorCount = 1, ErrorCode = EscrowCapabilityRequiredErrorCode,
        Message = $"SolanaOASIS has no reviewed escrow program, so it cannot {operation}. No transaction was submitted."
    };

    private static OASISResult<BridgeTransactionResponse> BridgeEscrowRequired(string operation)
    {
        var refused = EscrowCapabilityRequired<BridgeTransactionResponse>(operation);
        refused.Result = new BridgeTransactionResponse
        {
            TransactionId = string.Empty,
            IsSuccessful = false,
            ErrorMessage = refused.Message,
            Status = BridgeTransactionStatus.Canceled
        };
        return refused;
    }

    public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => EscrowCapabilityRequired<ITransactionResponse>("lock tokens");

    public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) => Task.FromResult(LockToken(request));

    public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => EscrowCapabilityRequired<ITransactionResponse>("unlock tokens");

    public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) => Task.FromResult(UnlockToken(request));

    public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request)
    {
        return GetBalanceAsync(request).GetAwaiter().GetResult();
    }

    public async Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request)
    {
        OASISResult<double> result = new OASISResult<double>();
        try
        {
            if(request==null || string.IsNullOrWhiteSpace(request.WalletAddress)) throw new ArgumentException("A wallet address is required.");
            if(!IsProviderActivated)
            {
                var activation=await ActivateProviderAsync();
                if(activation.IsError)
                {
                    OASISErrorHandling.HandleError(ref result,activation.Message,activation.Exception);
                    result.ErrorCode=activation.ErrorCode;return result;
                }
            }
            OASISResult<decimal> solResult = await _solanaService.GetAccountBalanceAsync(request);

            if (solResult.IsError)
            {
                OASISErrorHandling.HandleError(ref result,
                    solResult.Message,
                    solResult.Exception);
                result.ErrorCode=solResult.ErrorCode;
                return result;
            }
            else
                result.Result = Convert.ToDouble(solResult.Result);
        }
        catch (Exception e)
        {
            OASISErrorHandling.HandleError(ref result, $"Solana balance read failed: {e.Message}", e);
        }

        return result;
    }

    public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request)
    {
        return GetTransactionsAsync(request).GetAwaiter().GetResult();
    }

    public async Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request)
    {
        var result = new OASISResult<IList<IWalletTransaction>>();
        string errorMessage = "Error in GetTransactionsAsync method in SolanaOASIS. Reason: ";

        try
        {
            if(request==null || string.IsNullOrWhiteSpace(request.WalletAddress)) throw new ArgumentException("Wallet address is required.");
            if(request.FromBlock.HasValue && request.ToBlock.HasValue && request.FromBlock>request.ToBlock)
                throw new ArgumentException("The inclusive slot range is reversed.");
            var address=new PublicKey(request.WalletAddress);
            if(address.KeyBytes.Length!=32) throw new ArgumentException("Invalid Solana wallet address.");
            var transactions=new System.Collections.Generic.List<IWalletTransaction>();
            var seen=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            string before=null;
            while(true)
            {
                var page=await _rpcClient.GetSignaturesForAddressAsync(address.Key,1000,before,null,Solnet.Rpc.Types.Commitment.Finalized);
                if(!page.WasSuccessful) throw new InvalidOperationException($"Solana history RPC failed: {page.Reason}");
                if(page.Result==null) throw new InvalidDataException("Solana history RPC returned no result.");
                bool belowRange=false;
                foreach(var item in page.Result)
                {
                    if(string.IsNullOrWhiteSpace(item.Signature) || !seen.Add(item.Signature))
                        throw new InvalidDataException("Solana history contains an empty or repeated signature.");
                    if(request.FromBlock.HasValue && item.Slot<request.FromBlock.Value) {belowRange=true;continue;}
                    if(request.ToBlock.HasValue && item.Slot>request.ToBlock.Value) continue;
                    var summary=new WalletTransaction {
                        NativeTransactionId=item.Signature,NativeOperation="account transaction (amount not decoded)",
                        NativeExecutionResult=item.Error==null ? "succeeded":"failed",
                        NativeError=item.Error==null ? null:JsonConvert.SerializeObject(item.Error),
                        CreatedDate=item.BlockTime.HasValue ? DateTimeOffset.FromUnixTimeSeconds(checked((long)item.BlockTime.Value)).UtcDateTime:default,
                        Description=$"Finalized Solana slot {item.Slot}; transfer amounts and counterparties are not decoded."
                    };
                    transactions.AddRange(await ReadNativeHistoryEffectsAsync(item,address.Key,summary));
                }
                if(page.Result.Count<1000 || belowRange) break;
                before=page.Result[page.Result.Count-1].Signature;
            }
            result.Result=transactions;
            result.Message=$"Retrieved {transactions.Count} finalized history rows; native SOL transfers decoded, other operations may remain undecoded.";
        }
        catch(Exception cause) {OASISErrorHandling.HandleError(ref result,errorMessage+cause.Message,cause);}
        return result;
    }

    public OASISResult<IKeyPairAndWallet> GenerateKeyPair()
    {
        return GenerateKeyPairAsync().Result;
    }

    public async Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync()
    {
        var result = new OASISResult<IKeyPairAndWallet>();
        string errorMessage = "Error in GenerateKeyPairAsync method in SolanaOASIS. Reason: ";

        try
        {
            //if (!IsProviderActivated)
            //{
            //    OASISErrorHandling.HandleError(ref result, "Solana provider is not activated");
            //    return result;
            //}

            // Generate a new Solana wallet using Solnet.Wallet SDK (production-ready)
            var mnemonic = new Solnet.Wallet.Bip39.Mnemonic(Solnet.Wallet.Bip39.WordList.English, Solnet.Wallet.Bip39.WordCount.Twelve);
            var wallet = new Solnet.Wallet.Wallet(mnemonic);
            var account = wallet.Account;

            // Create key pair structure using Solana SDK values directly
            //var keyPair = KeyHelper.GenerateKeyValuePairAndWalletAddress();
            //if (keyPair != null)
            //{
            //    keyPair.PrivateKey = Convert.ToBase64String(account.PrivateKey.KeyBytes);
            //    keyPair.PublicKey = account.PublicKey.Key;
            //    keyPair.WalletAddressLegacy = account.PublicKey.Key;
            //}

            result.Result = new KeyPairAndWallet()
            {
                PrivateKey = account.PrivateKey.Key,
                PublicKey = account.PublicKey.Key,
                WalletAddressLegacy = account.PublicKey.Key
            };
            result.IsError = false;
            result.Message = "Key pair generated successfully.";
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }
        return result;
    }




    public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string accountAddress, CancellationToken token = default)
    {
        var result = new OASISResult<decimal>();
        try
        {
            if (!IsProviderActivated)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Solana provider: {activateResult.Message}");
                    return result;
                }
            }

            if (string.IsNullOrWhiteSpace(accountAddress))
            {
                OASISErrorHandling.HandleError(ref result, "Account address is required");
                return result;
            }

            var balanceRequest = new GetWeb3WalletBalanceRequest
            {
                WalletAddress = accountAddress
            };

            var balanceResult = await _solanaService.GetAccountBalanceAsync(balanceRequest);
            if (balanceResult.IsError)
            {
                OASISErrorHandling.HandleError(ref result, balanceResult.Message, balanceResult.Exception);
                return result;
            }

            result.Result = balanceResult.Result;
            result.IsError = false;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error getting account balance: {ex.Message}", ex);
        }
        return result;
    }

    public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
    {
        var result = new OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>();
        try
        {
            if (!IsProviderActivated)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Solana provider: {activateResult.Message}");
                    return result;
                }
            }

            // Generate a new Solana wallet
            var mnemonic = new Solnet.Wallet.Bip39.Mnemonic(Solnet.Wallet.Bip39.WordList.English, Solnet.Wallet.Bip39.WordCount.Twelve);
            var wallet = new Solnet.Wallet.Wallet(mnemonic);
            var account = wallet.Account;

            result.Result = (
                PublicKey: account.PublicKey.Key,
                PrivateKey: account.PrivateKey.Key,
                SeedPhrase: mnemonic.ToString()
            );
            result.IsError = false;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error creating account: {ex.Message}", ex);
        }
        return result;
    }

    public async Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
    {
        var result = new OASISResult<(string PublicKey, string PrivateKey)>();
        try
        {
            if (!IsProviderActivated)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Solana provider: {activateResult.Message}");
                    return result;
                }
            }

            if (string.IsNullOrWhiteSpace(seedPhrase))
            {
                OASISErrorHandling.HandleError(ref result, "Seed phrase is required");
                return result;
            }

            // Restore wallet from seed phrase
            var mnemonic = new Solnet.Wallet.Bip39.Mnemonic(seedPhrase, Solnet.Wallet.Bip39.WordList.English);
            var wallet = new Solnet.Wallet.Wallet(mnemonic);
            var account = wallet.Account;

            result.Result = (
                PublicKey: account.PublicKey.Key,
                PrivateKey: account.PrivateKey.Key
            );
            result.IsError = false;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error restoring account: {ex.Message}", ex);
        }
        return result;
    }

    // A bridge withdrawal locks the sender's tokens for the destination payout.
    public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
        => Task.FromResult(BridgeEscrowRequired("lock tokens for a bridge withdrawal"));

    public async Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
    {
        var result = new OASISResult<BridgeTransactionResponse>();
        try
        {
            if (!IsProviderActivated)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Solana provider: {activateResult.Message}");
                    return result;
                }
            }

            if (string.IsNullOrWhiteSpace(receiverAccountAddress))
            {
                OASISErrorHandling.HandleError(ref result, "Receiver account address is required");
                return result;
            }

            if (amount <= 0)
            {
                OASISErrorHandling.HandleError(ref result, "Amount must be greater than zero");
                return result;
            }

            // For bridge deposits, we send from the OASIS bridge pool to the receiver
            var sendRequest = new SendTransactionRequest
            {
                FromAccount = new BaseAccountRequest { PublicKey = _oasisSolanaAccount.PublicKey.Key },
                ToAccount = new BaseAccountRequest { PublicKey = receiverAccountAddress },
                Amount = (ulong)(amount * 1_000_000_000), // Convert SOL to lamports
                Lampposts = (ulong)(amount * 1_000_000_000), // Convert SOL to lamports
                MemoText = "Bridge Deposit"
            };

            var transactionResult = await _solanaService.SendTransaction(sendRequest);
            if (transactionResult.IsError)
            {
                result.Result = new BridgeTransactionResponse
                {
                    TransactionId = string.Empty,
                    IsSuccessful = false,
                    ErrorMessage = transactionResult.Message,
                    Status = BridgeTransactionStatus.Canceled
                };
                OASISErrorHandling.HandleError(ref result, transactionResult.Message, transactionResult.Exception);
                return result;
            }

            result.Result = new BridgeTransactionResponse
            {
                TransactionId = transactionResult.Result.TransactionHash,
                IsSuccessful = true,
                Status = BridgeTransactionStatus.Pending
            };
            result.IsError = false;
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error depositing: {ex.Message}", ex);
            result.Result = new BridgeTransactionResponse
            {
                TransactionId = string.Empty,
                IsSuccessful = false,
                ErrorMessage = ex.Message,
                Status = BridgeTransactionStatus.Canceled
            };
        }
        return result;
    }

}

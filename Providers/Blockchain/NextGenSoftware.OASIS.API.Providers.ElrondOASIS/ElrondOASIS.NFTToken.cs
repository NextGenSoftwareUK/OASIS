using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Linq;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.ElrondOASIS
{
    public partial class ElrondOASIS
    {
    // NFT-specific lock/unlock methods
    public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("lock an NFT");

    public Task<OASISResult<IWeb3NFTTransactionResponse>> LockNFTAsync(ILockWeb3NFTRequest request) => Task.FromResult(LockNFT(request));

    public OASISResult<IWeb3NFTTransactionResponse> UnlockNFT(IUnlockWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("unlock an NFT");

    public Task<OASISResult<IWeb3NFTTransactionResponse>> UnlockNFTAsync(IUnlockWeb3NFTRequest request) => Task.FromResult(UnlockNFT(request));

    public OASISResult<IWeb3NFTTransactionResponse> BurnNFT(IBurnWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("burn an NFT");

    public Task<OASISResult<IWeb3NFTTransactionResponse>> BurnNFTAsync(IBurnWeb3NFTRequest request) => Task.FromResult(BurnNFT(request));

    // NFT Bridge Methods
    public Task<OASISResult<BridgeTransactionResponse>> WithdrawNFTAsync(string nftTokenAddress, string tokenId, string senderAccountAddress, string senderPrivateKey) => Task.FromResult(UnsupportedBridge("withdraw an NFT"));

    public Task<OASISResult<BridgeTransactionResponse>> DepositNFTAsync(string nftTokenAddress, string tokenId, string receiverAccountAddress, string sourceTransactionHash = null) => Task.FromResult(UnsupportedBridge("deposit an NFT"));


    OASISResult<ITransactionResponse> IOASISBlockchainStorageProvider.SendToken(ISendWeb3TokenRequest request) => ((IOASISBlockchainStorageProvider)this).SendTokenAsync(request).Result;
    Task<OASISResult<ITransactionResponse>> IOASISBlockchainStorageProvider.SendTokenAsync(ISendWeb3TokenRequest request) => Task.FromResult(Unsupported<ITransactionResponse>("send a token"));
    OASISResult<ITransactionResponse> IOASISBlockchainStorageProvider.MintToken(IMintWeb3TokenRequest request) => ((IOASISBlockchainStorageProvider)this).MintTokenAsync(request).Result;
    Task<OASISResult<ITransactionResponse>> IOASISBlockchainStorageProvider.MintTokenAsync(IMintWeb3TokenRequest request) => Task.FromResult(Unsupported<ITransactionResponse>("mint a token"));
    OASISResult<ITransactionResponse> IOASISBlockchainStorageProvider.BurnToken(IBurnWeb3TokenRequest request) => ((IOASISBlockchainStorageProvider)this).BurnTokenAsync(request).Result;
    Task<OASISResult<ITransactionResponse>> IOASISBlockchainStorageProvider.BurnTokenAsync(IBurnWeb3TokenRequest request) => Task.FromResult(Unsupported<ITransactionResponse>("burn a token"));
    OASISResult<ITransactionResponse> IOASISBlockchainStorageProvider.LockToken(ILockWeb3TokenRequest request) => ((IOASISBlockchainStorageProvider)this).LockTokenAsync(request).Result;
    Task<OASISResult<ITransactionResponse>> IOASISBlockchainStorageProvider.LockTokenAsync(ILockWeb3TokenRequest request) => Task.FromResult(Unsupported<ITransactionResponse>("lock a token"));
    OASISResult<ITransactionResponse> IOASISBlockchainStorageProvider.UnlockToken(IUnlockWeb3TokenRequest request) => ((IOASISBlockchainStorageProvider)this).UnlockTokenAsync(request).Result;
    Task<OASISResult<ITransactionResponse>> IOASISBlockchainStorageProvider.UnlockTokenAsync(IUnlockWeb3TokenRequest request) => Task.FromResult(Unsupported<ITransactionResponse>("unlock a token"));
    OASISResult<double> IOASISBlockchainStorageProvider.GetBalance(IGetWeb3WalletBalanceRequest request) => ((IOASISBlockchainStorageProvider)this).GetBalanceAsync(request).Result;
    async Task<OASISResult<double>> IOASISBlockchainStorageProvider.GetBalanceAsync(IGetWeb3WalletBalanceRequest request)
    {
        var result = new OASISResult<double>();
        if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress)) { OASISErrorHandling.HandleError(ref result, "Wallet address required"); return result; }
        var balanceResult = await GetAccountBalanceAsync(request.WalletAddress);
        if (!balanceResult.IsError && balanceResult.Result >= 0) { result.Result = (double)balanceResult.Result; result.IsError = false; result.Message = balanceResult.Message; }
        else { result.IsError = true; result.Message = balanceResult.Message; result.Exception = balanceResult.Exception; }
        return result;
    }
    OASISResult<IList<IWalletTransaction>> IOASISBlockchainStorageProvider.GetTransactions(IGetWeb3TransactionsRequest request) => ((IOASISBlockchainStorageProvider)this).GetTransactionsAsync(request).Result;
    Task<OASISResult<IList<IWalletTransaction>>> IOASISBlockchainStorageProvider.GetTransactionsAsync(IGetWeb3TransactionsRequest request)
    {
        var result = new OASISResult<IList<IWalletTransaction>>();
        result.Result = new List<IWalletTransaction>();
        if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress)) { OASISErrorHandling.HandleError(ref result, "Wallet address required"); return Task.FromResult(result); }
        OASISErrorHandling.HandleError(ref result, "GetTransactions for Elrond requires gateway transaction history endpoint.");
        return Task.FromResult(result);
    }
    OASISResult<IKeyPairAndWallet> IOASISBlockchainStorageProvider.GenerateKeyPair() => ((IOASISBlockchainStorageProvider)this).GenerateKeyPairAsync().Result;
    async Task<OASISResult<IKeyPairAndWallet>> IOASISBlockchainStorageProvider.GenerateKeyPairAsync()
    {
        var result = new OASISResult<IKeyPairAndWallet>();
        try
        {
            var accountResult = await CreateAccountAsync(CancellationToken.None);
            if (accountResult.IsError) { OASISErrorHandling.HandleError(ref result, accountResult.Message, accountResult.Exception); return result; }
            result.Result = new KeyHelper.KeyPairAndWallet
            {
                PublicKey = accountResult.Result.PublicKey,
                PrivateKey = accountResult.Result.PrivateKey,
                WalletAddressLegacy = ElrondKeys.Address(Convert.FromHexString(accountResult.Result.PublicKey))
            };
            result.Message = accountResult.Message;
        }
        catch (Exception ex) { result.Exception = ex; OASISErrorHandling.HandleError(ref result, ex.Message); }
        return result;
    }


    }
}

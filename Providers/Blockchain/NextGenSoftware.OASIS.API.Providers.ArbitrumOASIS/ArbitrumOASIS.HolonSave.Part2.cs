using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.Hex.HexTypes;
using Nethereum.JsonRpc.Client;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Signer;
using Nethereum.Util;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.Utilities.ExtentionMethods;
using static NextGenSoftware.Utilities.KeyHelper;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using NextGenSoftware.OASIS.Providers.Shared.Evm;

namespace NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS;

public sealed partial class ArbitrumOASIS
{

    public OASISResult<ITransactionResponse> SendTransaction(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
    {
        return SendTransactionAsync(fromWalletAddress, toWalletAddress, amount, memoText).Result;
    }

    // This overload carries no key for fromWalletAddress, and the configured key never signs on another wallet's behalf,
    // so it cannot send. Use SendTokenAsync with the owner's key, or a send by avatar.
    public Task<OASISResult<ITransactionResponse>> SendTransactionAsync(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
    {
        OASISResult<ITransactionResponse> result = new();
        OASISErrorHandling.HandleError(ref result, $"Error in SendTransactionAsync method in ArbitrumOASIS. Reason: A send from {fromWalletAddress} needs that wallet's own key. Nothing was submitted.");
        result.ErrorCode = OwnerKeyRequiredErrorCode;
        return Task.FromResult(result);
    }

    public OASISResult<ITransactionResponse> SendTransactionByDefaultWallet(Guid fromAvatarId, Guid toAvatarId, decimal amount)
    {
        return SendTransactionByDefaultWalletAsync(fromAvatarId, toAvatarId, amount).Result;
    }

    public Task<OASISResult<ITransactionResponse>> SendTransactionByDefaultWalletAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendFromCallerDefaultWalletAsync("SendTransactionByDefaultWalletAsync", null, amount,
            () => WalletManager.Instance.LoadCallerSigningDefaultWalletAsync(fromAvatarId, Chain),
            async () => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByIdAsync(toAvatarId, Chain), toAvatarId.ToString(), Chain));

    public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount).Result;

    public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, null);

    public Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        => SendFromCallerDefaultWalletAsync("SendTransactionByEmailAsync", token, amount,
            () => WalletManager.Instance.LoadCallerSigningDefaultWalletByEmailAsync(fromAvatarEmail, Chain),
            async () => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByEmailAsync(toAvatarEmail, Chain), toAvatarEmail, Chain));

    public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount).Result;

    public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount, null);

    public Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        => SendFromCallerDefaultWalletAsync("SendTransactionByIdAsync", token, amount,
            () => WalletManager.Instance.LoadCallerSigningDefaultWalletAsync(fromAvatarId, Chain),
            async () => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByIdAsync(toAvatarId, Chain), toAvatarId.ToString(), Chain));

    public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount).Result;

    public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount, null);

    public Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        => SendFromCallerDefaultWalletAsync("SendTransactionByUsernameAsync", token, amount,
            () => WalletManager.Instance.LoadCallerSigningDefaultWalletByUsernameAsync(fromAvatarUsername, Chain),
            async () => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByUsernameAsync(toAvatarUsername, false, false, false, Chain), toAvatarUsername, Chain));

    private const Core.Enums.ProviderType Chain = Core.Enums.ProviderType.ArbitrumOASIS;

    // A send by avatar is signed with the sender's own decrypted default Arbitrum wallet. The caller check runs before
    // anything is loaded: no wallet is decrypted unless the sender is the authenticated caller. These sends move native
    // ETH; another token is refused rather than sent as ETH.
    private async Task<OASISResult<ITransactionResponse>> SendFromCallerDefaultWalletAsync(string operation, string token, decimal amount,
        Func<Task<OASISResult<IProviderWallet>>> loadSender, Func<Task<OASISResult<IProviderWallet>>> loadReceiver)
    {
        string errorMessage = $"Error in {operation} method in ArbitrumOASIS. Reason: ";
        if (!string.IsNullOrWhiteSpace(token) && !string.Equals(token, "ETH", StringComparison.OrdinalIgnoreCase))
        {
            var refused = new OASISResult<ITransactionResponse>();
            OASISErrorHandling.HandleError(ref refused, string.Concat(errorMessage, $"Only native ETH can be sent by avatar; use SendTokenAsync for {token}. Nothing was submitted."));
            refused.ErrorCode = "WALLET_SEND_REQUEST_INVALID";
            return refused;
        }

        var senderWallet = await loadSender();
        if (senderWallet.IsError)
            return SendRefused(errorMessage, senderWallet);
        var receiver = await loadReceiver();
        if (receiver.IsError)
            return SendRefused(errorMessage, receiver);

        var result = await SendArbitrumTransaction(senderWallet.Result.PrivateKey, receiver.Result.WalletAddress, amount);
        if (result.IsError)
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, result.Message), result.Exception);
        return result;
    }

    private static OASISResult<ITransactionResponse> SendRefused(string errorMessage, OASISResult<IProviderWallet> lookup)
    {
        var refused = new OASISResult<ITransactionResponse>();
        OASISErrorHandling.HandleError(ref refused, string.Concat(errorMessage, lookup.Message), lookup.Exception);
        refused.ErrorCode = lookup.ErrorCode;
        return refused;
    }
}

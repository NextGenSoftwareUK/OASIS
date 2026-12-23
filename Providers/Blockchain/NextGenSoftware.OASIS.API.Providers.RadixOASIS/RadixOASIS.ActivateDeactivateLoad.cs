using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Entities;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Services.Radix;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Oracle;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Helpers;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Entities.DTOs;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Extensions;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.RadixOASIS;

public partial class RadixOASIS
{

    /// <summary>
    /// Stops the first-party oracle node if it is running; storage activation and deactivation are the base's.
    /// </summary>
    public override async Task<OASISResult<bool>> DeActivateProviderAsync()
    {
        if (_oracleNode.IsRunning)
            await _oracleNode.StopAsync().ConfigureAwait(false);
        return await base.DeActivateProviderAsync().ConfigureAwait(false);
    }

    public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().GetAwaiter().GetResult();

    // An XRD transfer is signed with the sender's own key. Every other operation would need a resource or lock component that OASIS
    // does not have, or would spend from the configured account, so it refuses.
    private const string UnsupportedReason = "OASIS signs only XRD transfers from an avatar's own Radix account.";

    private static OASISResult<T> Unsupported<T>(string operation) => UnsupportedProviderOperation.Refuse<T>(nameof(RadixOASIS), operation, UnsupportedReason);

    /// <summary>This call carries no signing key, so it cannot send from the caller's account. Use <see cref="SendTokenAsync"/>.</summary>
    public OASISResult<ITransactionResponse> SendTransaction(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
        => Unsupported<ITransactionResponse>("send a transaction without the sender's key");

    /// <inheritdoc cref="SendTransaction"/>
    public Task<OASISResult<ITransactionResponse>> SendTransactionAsync(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
        => Task.FromResult(SendTransaction(fromWalletAddress, toWalletAddress, amount, memoText));

    public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) => SendTokenAsync(request).GetAwaiter().GetResult();

    /// <summary>Sends XRD from the sender's own account, signed with the sender's own key. The result is the submitted intent hash; the
    /// transfer is final only once <see cref="GetTransactionStatusAsync"/> reports it as completed.</summary>
    public async Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request)
    {
        var result = new OASISResult<ITransactionResponse>();
        if (request == null || string.IsNullOrWhiteSpace(request.FromWalletAddress) || string.IsNullOrWhiteSpace(request.ToWalletAddress))
        {
            OASISErrorHandling.HandleError(ref result, "The sender's and the receiver's Radix account addresses are required.");
            return result;
        }

        if (!string.IsNullOrWhiteSpace(request.FromTokenAddress) && !string.Equals(request.FromTokenAddress, "XRD", StringComparison.OrdinalIgnoreCase)
            && request.FromTokenAddress != RadixBridgeHelper.MainNetXrdAddress && request.FromTokenAddress != RadixBridgeHelper.StokeNetXrdAddress)
            return Unsupported<ITransactionResponse>("send a token other than XRD");

        if (string.IsNullOrWhiteSpace(request.OwnerPrivateKey))
        {
            OASISErrorHandling.HandleError(ref result, "A Radix transfer must be signed with the sender's own key, and none was supplied. Nothing was submitted.");
            result.ErrorCode = WalletManager.OwnerKeyRequiredErrorCode;
            return result;
        }

        var sent = await _radixService.TransferAsync(request.Amount, request.FromWalletAddress, request.OwnerPrivateKey, request.ToWalletAddress);
        if (sent.IsError || sent.Result == null)
        {
            OASISErrorHandling.HandleError(ref result, sent.Message ?? "The Radix transfer was not submitted.");
            return result;
        }

        result.Result = new TransactionResponse { TransactionResult = sent.Result.TransactionId };
        result.Message = "The Radix transfer was submitted and is waiting to be committed.";
        return result;
    }

    public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) => Unsupported<ITransactionResponse>("mint a token");

    public Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request) => Task.FromResult(MintToken(request));

    public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request) => Unsupported<ITransactionResponse>("burn a token");

    public Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request) => Task.FromResult(BurnToken(request));

    public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => Unsupported<ITransactionResponse>("lock a token");

    public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) => Task.FromResult(LockToken(request));

    public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => Unsupported<ITransactionResponse>("unlock a token");

    public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) => Task.FromResult(UnlockToken(request));
}

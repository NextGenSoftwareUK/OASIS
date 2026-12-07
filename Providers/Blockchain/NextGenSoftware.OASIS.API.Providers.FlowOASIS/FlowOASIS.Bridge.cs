using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    /// Lock, unlock, withdraw and deposit of native FLOW. The bridge pool is the OASIS signer account the provider is
    /// configured with (the same pattern as the EVM providers, where the OASIS account is the pool). A lock is recorded in
    /// the provider's own encrypted storage so unlock returns exactly the locked amount to the locking account, once.
    /// </summary>
    public partial class FlowOASIS
    {
        private string _poolAddress;
        private string _poolPrivateKey;

        private sealed record FlowTokenLock(string From, decimal Amount, bool Releasing);

        private const string NoPool = "FlowOASIS has no bridge pool account: construct it with the access node, contract, signer address and signer key.";

        private static string LockKey(Guid lockId) => "oasis/tokenlock/" + lockId.ToString("N");

        private async Task<string> TransferFlowAsync(string from, string privateKey, string to, decimal amount)
        {
            var sent = await SendTokenAsync(new NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests.SendWeb3TokenRequest
            { FromWalletAddress = from, OwnerPrivateKey = privateKey, ToWalletAddress = to, Amount = amount });
            if (sent.IsError) throw new InvalidOperationException(sent.Message, sent.Exception);
            return sent.Result.TransactionResult;
        }

        private static OASISResult<ITransactionResponse> Done(string transactionId)
            => new() { Result = new NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses.TransactionResponse { TransactionResult = transactionId }, IsSaved = true };

        public async Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request)
        {
            var result = new OASISResult<ITransactionResponse>();
            try
            {
                if (_poolAddress == null) { OASISErrorHandling.HandleError(ref result, NoPool); return result; }
                if (request == null || request.LockId == Guid.Empty || request.Amount <= 0 || string.IsNullOrWhiteSpace(request.FromWalletAddress) || string.IsNullOrWhiteSpace(request.FromWalletPrivateKey))
                { OASISErrorHandling.HandleError(ref result, "LockId, a positive Amount, FromWalletAddress and FromWalletPrivateKey are required."); return result; }
                var key = LockKey(request.LockId);
                if (await Backend.GetAsync(key) != null) { OASISErrorHandling.HandleError(ref result, "This LockId is already in use."); return result; }
                // Record first so the same LockId cannot lock twice; remove it again if the transfer does not seal.
                await Backend.PutAsync(key, JsonSerializer.Serialize(new FlowTokenLock(request.FromWalletAddress, request.Amount, false)));
                try { return Done(await TransferFlowAsync(request.FromWalletAddress, request.FromWalletPrivateKey, _poolAddress, request.Amount)); }
                catch { await Backend.DeleteAsync(key); throw; }
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"Error locking FLOW: {ex.Message}", ex); }
            return result;
        }

        public async Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request)
        {
            var result = new OASISResult<ITransactionResponse>();
            try
            {
                if (_poolAddress == null) { OASISErrorHandling.HandleError(ref result, NoPool); return result; }
                if (request == null || request.LockId == Guid.Empty) { OASISErrorHandling.HandleError(ref result, "LockId is required."); return result; }
                var key = LockKey(request.LockId);
                var stored = await Backend.GetAsync(key);
                if (stored == null) { OASISErrorHandling.HandleError(ref result, "No FLOW lock exists for this LockId."); return result; }
                var record = JsonSerializer.Deserialize<FlowTokenLock>(stored);
                if (record.Releasing) { OASISErrorHandling.HandleError(ref result, "A release of this lock was already submitted; reconcile it on chain before retrying."); return result; }
                // Mark before paying out: an unknown transfer outcome must never allow a second payment.
                await Backend.PutAsync(key, JsonSerializer.Serialize(record with { Releasing = true }));
                var transaction = await TransferFlowAsync(_poolAddress, _poolPrivateKey, record.From, record.Amount);
                await Backend.DeleteAsync(key);
                return Done(transaction);
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"Error unlocking FLOW: {ex.Message}", ex); }
            return result;
        }

        private async Task<OASISResult<BridgeTransactionResponse>> BridgeAsync(string from, string privateKey, string to, decimal amount)
        {
            var result = new OASISResult<BridgeTransactionResponse>();
            try
            {
                if (_poolAddress == null) { OASISErrorHandling.HandleError(ref result, NoPool); return result; }
                var transaction = await TransferFlowAsync(from, privateKey, to, amount);
                result.Result = new BridgeTransactionResponse { TransactionId = transaction, IsSuccessful = true, Status = BridgeTransactionStatus.Completed };
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"FLOW bridge transfer failed: {ex.Message}", ex); }
            return result;
        }

        /// <summary>The Flow address that signs a burn is the avatar's stored Flow wallet; it is never guessed.</summary>
        private static async Task<string> ResolveAvatarFlowAddressAsync(Guid avatarId, string publicKey)
        {
            var wallets = await NextGenSoftware.OASIS.API.Core.Managers.WalletManager.Instance.LoadProviderWalletsForAvatarByIdAsync(avatarId);
            if (wallets.IsError || wallets.Result == null || !wallets.Result.TryGetValue(Core.Enums.ProviderType.FlowOASIS, out var flowWallets))
                return null;
            var addresses = flowWallets.Where(w => string.IsNullOrWhiteSpace(publicKey) || string.Equals(w.PublicKey, publicKey, StringComparison.OrdinalIgnoreCase))
                .Select(w => w.WalletAddress).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return addresses.Count == 1 ? addresses[0] : null;
        }

        public async Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request)
        {
            var result = new OASISResult<ITransactionResponse>();
            try
            {
                if (request == null || request.Amount <= 0 || request.BurntByAvatarId == Guid.Empty || string.IsNullOrWhiteSpace(request.OwnerPrivateKey))
                { OASISErrorHandling.HandleError(ref result, "BurntByAvatarId, OwnerPrivateKey and a positive Amount are required."); return result; }
                var address = await ResolveAvatarFlowAddressAsync(request.BurntByAvatarId, request.OwnerPublicKey);
                if (address == null)
                { OASISErrorHandling.HandleError(ref result, "The avatar has no single stored Flow wallet matching this request, so the signing address is unknown."); return result; }
                var host = new Uri(_accessNodeRestUrl).Host;
                var network = Uri.CheckHostName(host) != UriHostNameType.Dns || host == "localhost" ? "emulator"
                    : _accessNodeRestUrl.Contains("testnet", StringComparison.OrdinalIgnoreCase) ? "testnet" : "mainnet";
                var burnt = await new FlowSdkBridge().InvokeAsync(new
                {
                    operation = "burnFlow",
                    endpoint = _accessNodeRestUrl,
                    network,
                    signer = new { address, privateKey = request.OwnerPrivateKey, keyId = 0, algorithm = "ECDSA_P256" },
                    amount = request.Amount.ToString("0.########", CultureInfo.InvariantCulture)
                });
                return Done(burnt.GetProperty("transactionId").GetString());
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"Error burning FLOW: {ex.Message}", ex); }
            return result;
        }

        public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
            => BridgeAsync(senderAccountAddress, senderPrivateKey, _poolAddress, amount);

        public Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
            => BridgeAsync(_poolAddress, _poolPrivateKey, receiverAccountAddress, amount);
    }
}

using System;
using Newtonsoft.Json.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ZcashOASIS.Infrastructure.Services.Zcash
{
    public class ZcashBridgeService : IOASISBridge
    {
        private readonly ZcashRPCClient _rpcClient;

        /// <summary>Blocks on top of a transaction before it counts as final. zcashd can still reorganise a shallower one away.</summary>
        private const long RequiredConfirmations = 10;

        public ZcashBridgeService(ZcashRPCClient rpcClient)
        {
            _rpcClient = rpcClient;
        }

        #region IOASISBridge Implementation

        public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string accountAddress, CancellationToken token = default)
        {
            if (string.IsNullOrWhiteSpace(accountAddress))
            {
                var result = new OASISResult<decimal>();
                result.IsError = true;
                result.Message = "Address is required";
                return result;
            }

            return await _rpcClient.GetBalanceAsync(accountAddress);
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
        {
            // Zcash RPC can generate new addresses but does not return private keys via RPC for security reasons.
            // We'll return the address and note that the private key/seed must be managed in the local wallet.
            var addressResult = await _rpcClient.GetNewAddressAsync();
            if (addressResult.IsError)
            {
                var result = new OASISResult<(string, string, string)>();
                result.IsError = true;
                result.Message = addressResult.Message;
                return result;
            }

            var message = "Private key/seed management must be handled by the node wallet. Use z_exportwallet for backups.";
            return new OASISResult<(string, string, string)>((addressResult.Result, string.Empty, string.Empty))
            {
                Message = message
            };
        }

        public Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
        {
            // Not supported via RPC without wallet import operations.
            var result = new OASISResult<(string, string)>();
            result.IsError = true;
            result.Message = "Zcash RPC does not support restoring accounts via API. Import wallet manually.";
            return Task.FromResult(result);
        }

        public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
            => Task.FromResult(UnsupportedBridge("withdraw tokens to a bridge"));

        public Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
            => Task.FromResult(UnsupportedBridge("deposit tokens from a bridge"));

        /// <summary>A transaction is complete only once the chain has confirmed it. A negative count means it conflicts with one that was mined.</summary>
        public async Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default)
        {
            var transaction = await _rpcClient.GetTransactionAsync(transactionHash);
            if (transaction.IsError || (transaction.Result as JObject)?["confirmations"] is not JValue { Type: JTokenType.Integer } confirmations)
                return new OASISResult<BridgeTransactionStatus>
                {
                    IsError = true,
                    ErrorCount = 1,
                    Message = transaction.IsError ? transaction.Message : "The Zcash node reported no confirmations for this transaction.",
                    Result = BridgeTransactionStatus.NotFound
                };

            var confirmed = confirmations.Value<long>();
            return new OASISResult<BridgeTransactionStatus>(confirmed < 0 ? BridgeTransactionStatus.Canceled
                : confirmed < RequiredConfirmations ? BridgeTransactionStatus.Pending
                : BridgeTransactionStatus.Completed);
        }

        #endregion

        private static OASISResult<BridgeTransactionResponse> UnsupportedBridge(string operation)
            => UnsupportedProviderOperation.RefuseBridge(nameof(ZcashOASIS), operation, ZcashOASIS.UnsupportedReason);
    }
}


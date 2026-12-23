using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MidenOASIS.Models;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MidenOASIS.Infrastructure.Services.Miden
{
    public class MidenBridgeService : IOASISBridge
    {
        private readonly IMidenService _midenService;
        private readonly string _bridgePoolAddress;

        public MidenBridgeService(IMidenService midenService)
        {
            _midenService = midenService;
            _bridgePoolAddress = Environment.GetEnvironmentVariable("MIDEN_BRIDGE_POOL_ADDRESS") ?? "miden_bridge_pool";
        }

        public string GetBridgePoolAddress() => _bridgePoolAddress;

        public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string accountAddress, CancellationToken token = default)
        {
            var result = new OASISResult<decimal>();
            try
            {
                if (string.IsNullOrWhiteSpace(accountAddress))
                {
                    result.IsError = true;
                    result.Message = "Address is required";
                    return result;
                }

                var balanceResult = await _midenService.GetAccountBalanceAsync(accountAddress);
                result.Result = balanceResult.Result;
                result.IsError = balanceResult.IsError;
                result.Message = balanceResult.Message;
            }
            catch (Exception ex)
            {
                result.IsError = true;
                result.Message = ex.Message;
                result.Exception = ex;
            }
            return result;
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
        {
            var result = new OASISResult<(string, string, string)>();
            try
            {
                var createResult = await _midenService.CreateAccountAsync();
                result.Result = createResult.Result;
                result.IsError = createResult.IsError;
                result.Message = createResult.Message;
            }
            catch (Exception ex)
            {
                result.IsError = true;
                result.Message = ex.Message;
                result.Exception = ex;
            }
            return result;
        }

        public Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
        {
            return _midenService.RestoreAccountAsync(seedPhrase);
        }

        public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
            => Task.FromResult(UnsupportedBridge("withdraw tokens to a bridge"));

        public Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
            => Task.FromResult(UnsupportedBridge("deposit tokens from a bridge"));

        public Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default)
            => Task.FromResult(UnsupportedProviderOperation.RefuseStatus(nameof(MidenOASIS), "It submits no transfers, and reads no receipts from a Miden node."));

        private static OASISResult<BridgeTransactionResponse> UnsupportedBridge(string operation)
            => UnsupportedProviderOperation.RefuseBridge(nameof(MidenOASIS), operation, MidenOASIS.UnsupportedReason);
    }
}


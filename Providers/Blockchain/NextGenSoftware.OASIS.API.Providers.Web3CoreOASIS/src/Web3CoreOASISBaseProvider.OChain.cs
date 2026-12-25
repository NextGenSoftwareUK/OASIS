using System;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nethereum.Hex.HexConvertors.Extensions;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

/// <summary>OCHAIN anchors on every EVM chain: the text is the data of a transaction the account sends to itself.</summary>
public partial class Web3CoreOASISBaseProvider : IOChainAnchorProvider
{
    public async Task<OASISResult<OChainNetwork>> ReadAnchorNetworkAsync(CancellationToken cancellationToken = default)
    {
        try { return new OASISResult<OChainNetwork>(await RequireAnchorNetworkAsync(cancellationToken).ConfigureAwait(false)) { IsLoaded = true }; }
        catch (Exception error) when (error is not OperationCanceledException) { return AnchorFailure<OChainNetwork>(error); }
    }

    public async Task<OASISResult<OChainReceipt>> WriteAnchorAsync(string text, bool allowMainnet, decimal? maximumFee, CancellationToken cancellationToken = default)
    {
        OChainNetwork network = null;
        try
        {
            ArgumentException.ThrowIfNullOrEmpty(text);
            network = await RequireAnchorNetworkAsync(cancellationToken).ConfigureAwait(false);
            network.Require(allowMainnet);
            // Asked first: on a node that cannot say which blocks are final, the anchor could never be confirmed.
            await _web3CoreOASIS.ReadBlockHeightsAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            // The signature names the configured chain id, so no other network can accept this transaction.
            var sender = _web3CoreOASIS.ForContractTransaction(_chainPrivateKey, _web3CoreOASIS.SigningAddress, "[]");
            var receipt = await sender.SendDataAsync(Encoding.UTF8.GetBytes(text),
                network.IsTestNetwork ? null : Nethereum.Web3.Web3.Convert.ToWei(maximumFee ?? 0)).ConfigureAwait(false);
            var written = new OChainReceipt
            {
                TransactionId = receipt.TransactionHash, Network = network.Id,
                Fee = receipt.GasUsed == null || receipt.EffectiveGasPrice == null ? null
                    : Nethereum.Web3.Web3.Convert.FromWei(receipt.GasUsed.Value * receipt.EffectiveGasPrice.Value)
            };
            // The transaction is on the chain and paid for, so nothing that fails now, a cancellation included, may lose its id.
            // Not final is the safe answer: the transaction is looked up later instead of being sent again.
            try { written.IsFinal = await IsFinalAsync(network, receipt.BlockNumber?.Value, cancellationToken).ConfigureAwait(false); }
            catch (Exception) { written.IsFinal = false; }
            return new OASISResult<OChainReceipt>(written) { IsSaved = true };
        }
        catch (Web3MutationReconciliationException error)
        {
            var failed = AnchorFailure<OChainReceipt>(error);
            if (!string.IsNullOrEmpty(error.OriginalTransactionId))
                failed.Result = new OChainReceipt { TransactionId = error.OriginalTransactionId, Network = network?.Id };
            return failed;
        }
        catch (Exception error) when (error is not OperationCanceledException) { return AnchorFailure<OChainReceipt>(error); }
    }

    public async Task<OASISResult<OChainOnChain>> ReadAnchorAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentException.ThrowIfNullOrEmpty(transactionId);
            var network = await RequireAnchorNetworkAsync(cancellationToken).ConfigureAwait(false);
            var transaction = await _web3CoreOASIS.ReadTransactionAsync(transactionId).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (transaction == null) return new OASISResult<OChainOnChain> { Message = "The chain has no transaction " + transactionId + "." };
            var receipt = await _web3CoreOASIS.ReadOriginalReceiptAsync(transactionId).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (receipt?.Status == null) throw new InvalidOperationException("Transaction " + transactionId + " is still waiting to be included in a block.");
            if (receipt.Status.Value != 1) return new OASISResult<OChainOnChain> { Message = "Transaction " + transactionId + " failed on the chain." };
            if (!string.Equals(transaction.From, _web3CoreOASIS.SigningAddress, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Transaction " + transactionId + " was not sent by this node's account.");
            return new OASISResult<OChainOnChain>(new OChainOnChain
            {
                Text = Encoding.UTF8.GetString(transaction.Input.HexToByteArray()),
                IsFinal = await IsFinalAsync(network, receipt.BlockNumber?.Value, cancellationToken).ConfigureAwait(false)
            }) { IsLoaded = true };
        }
        catch (Exception error) when (error is not OperationCanceledException) { return AnchorFailure<OChainOnChain>(error); }
    }

    // Before its block is final, a chain can still replace the block and drop the transaction.
    private async Task<bool> IsFinalAsync(OChainNetwork network, BigInteger? block, CancellationToken cancellationToken)
    {
        if (block == null) return false;
        var (newest, final) = await _web3CoreOASIS.ReadBlockHeightsAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        return block <= final && newest - block >= network.MinimumConfirmations;
    }

    private async Task<OChainNetwork> RequireAnchorNetworkAsync(CancellationToken cancellationToken)
    {
        if (_web3CoreOASIS == null) throw new InvalidOperationException(Web3CoreOASISBaseProviderHelper.ProviderNotActivatedError);
        if (_expectedChainId is not { } expected || expected <= 0)
            throw new InvalidOperationException(ProviderType.Value + " needs its chain id in the DNA before it can write anchors.");
        var actual = await _web3CoreOASIS.ReadChainIdAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        if (actual != expected) throw new InvalidOperationException("The node is on chain " + actual + " but the DNA names chain " + expected + ".");
        return OChainNetwork.Evm(actual);
    }

    private static OASISResult<T> AnchorFailure<T>(Exception error) => new()
    {
        IsError = true, ErrorCount = 1, ErrorCode = (error as OChainException)?.Code, Message = error.Message, Exception = error is OChainException ? null : error
    };
}

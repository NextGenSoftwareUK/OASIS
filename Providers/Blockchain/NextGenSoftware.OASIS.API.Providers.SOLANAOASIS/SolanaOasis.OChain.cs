using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;

/// <summary>OCHAIN anchors on Solana: the text is one public memo.</summary>
public partial class SolanaOASIS : IOChainAnchorProvider
{
    public async Task<OASISResult<OChainNetwork>> ReadAnchorNetworkAsync(CancellationToken cancellationToken = default)
    {
        try { return new OASISResult<OChainNetwork>(await RequireAnchorNetworkAsync(cancellationToken).ConfigureAwait(false)) { IsLoaded = true }; }
        catch (Exception error) when (error is not OperationCanceledException) { return AnchorFailure<OChainNetwork>(error); }
    }

    public async Task<OASISResult<OChainReceipt>> WriteAnchorAsync(string text, bool allowMainnet, CancellationToken cancellationToken = default)
    {
        OChainNetwork network = null;
        try
        {
            ArgumentException.ThrowIfNullOrEmpty(text);
            var repository = RequireAnchorRepository();
            network = await RequireAnchorNetworkAsync(cancellationToken).ConfigureAwait(false);
            network.Require(allowMainnet);
            var signature = await repository.WriteTextMemoAsync(text).ConfigureAwait(false);
            return new OASISResult<OChainReceipt>(new OChainReceipt { TransactionId = signature, Network = network.Id }) { IsSaved = true };
        }
        catch (SolanaTransactionReconciliationException error)
        {
            var failed = AnchorFailure<OChainReceipt>(error);
            failed.Result = new OChainReceipt { TransactionId = error.OriginalTransactionId, Network = network?.Id };
            return failed;
        }
        catch (Exception error) when (error is not OperationCanceledException) { return AnchorFailure<OChainReceipt>(error); }
    }

    public async Task<OASISResult<string>> ReadAnchorAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentException.ThrowIfNullOrEmpty(transactionId);
            var text = await RequireAnchorRepository().ReadTextMemoAsync(transactionId).WaitAsync(cancellationToken).ConfigureAwait(false);
            return text == null ? new OASISResult<string> { Message = "The chain has no successful transaction " + transactionId + "." } : new OASISResult<string>(text) { IsLoaded = true };
        }
        catch (Exception error) when (error is not OperationCanceledException) { return AnchorFailure<string>(error); }
    }

    private SolanaRepository RequireAnchorRepository()
        => _solanaRepository as SolanaRepository ?? throw new InvalidOperationException("Activate the Solana provider before anchoring.");

    private async Task<OChainNetwork> RequireAnchorNetworkAsync(CancellationToken cancellationToken)
    {
        var genesis = await _rpcClient.GetGenesisHashAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        if (genesis?.WasSuccessful != true || string.IsNullOrEmpty(genesis.Result)) throw new InvalidOperationException("The Solana node did not say which network it is on.");
        return OChainNetwork.Solana(genesis.Result, _rpcEndpoint);
    }

    private static OASISResult<T> AnchorFailure<T>(Exception error) => new()
    {
        IsError = true, ErrorCount = 1, ErrorCode = (error as OChainException)?.Code, Message = error.Message, Exception = error is OChainException ? null : error
    };
}

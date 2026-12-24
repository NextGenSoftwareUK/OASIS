using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Solnet.Rpc;
using Solnet.Rpc.Core.Http;
using Solnet.Rpc.Types;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;

/// <summary>The RPC calls a compressed mint needs. Every read throws when the node gives no answer.</summary>
public interface ISolanaMintRpc
{
    Task<byte[]> GetAccountDataAsync(PublicKey account);
    Task<bool> AccountExistsAsync(PublicKey account);
    Task<(string Blockhash, ulong LastValidBlockHeight)> GetLatestBlockhashAsync();
    /// <summary>Null when the node accepted the transaction, otherwise why it refused it.</summary>
    Task<string> SendAsync(byte[] transaction);
    /// <summary>Null when the node does not know the signature.</summary>
    Task<(bool Finalized, string Error)?> GetSignatureStatusAsync(string signature);
    Task<ulong> GetFinalizedBlockHeightAsync();
    Task<IReadOnlyList<byte[]>> GetNoopInstructionDataAsync(string signature);
}

public sealed class SolanaMintRpc(IRpcClient client) : ISolanaMintRpc
{
    public async Task<byte[]> GetAccountDataAsync(PublicKey account)
    {
        var response = Read(await client.GetAccountInfoAsync(account.Key, Commitment.Confirmed), "read an account");
        var data = response.Value?.Data?.FirstOrDefault()
            ?? throw new InvalidOperationException($"Account {account.Key} does not exist.");
        return Convert.FromBase64String(data);
    }

    public async Task<bool> AccountExistsAsync(PublicKey account) =>
        Read(await client.GetAccountInfoAsync(account.Key, Commitment.Confirmed), "read an account").Value != null;

    public async Task<(string Blockhash, ulong LastValidBlockHeight)> GetLatestBlockhashAsync()
    {
        var latest = Read(await client.GetLatestBlockHashAsync(Commitment.Confirmed), "read the latest blockhash").Value;
        return (latest.Blockhash, latest.LastValidBlockHeight);
    }

    public async Task<string> SendAsync(byte[] transaction)
    {
        var response = await client.SendTransactionAsync(transaction, false, Commitment.Confirmed);
        // No answer from the node is not a refusal: the transaction may have been forwarded, so its status is polled.
        return response.WasSuccessful || !response.WasHttpRequestSuccessful
            ? null
            : response.Reason;
    }

    public async Task<(bool Finalized, string Error)?> GetSignatureStatusAsync(string signature)
    {
        var status = Read(await client.GetSignatureStatusesAsync(new List<string> { signature }, true), "read the transaction status").Value?.FirstOrDefault();
        return status == null ? null : (status.ConfirmationStatus == "finalized", status.Error?.Type.ToString());
    }

    public async Task<ulong> GetFinalizedBlockHeightAsync() =>
        Read(await client.GetBlockHeightAsync(Commitment.Finalized), "read the block height");

    public async Task<IReadOnlyList<byte[]>> GetNoopInstructionDataAsync(string signature)
    {
        var response = await client.GetTransactionAsync(signature, Commitment.Finalized);
        var transaction = response.WasSuccessful ? response.Result : null;
        if (transaction?.Meta?.InnerInstructions == null) return Array.Empty<byte[]>();
        var keys = transaction.Transaction.Message.AccountKeys;
        return transaction.Meta.InnerInstructions.SelectMany(group => group.Instructions)
            .Where(i => i.ProgramIdIndex < keys.Length && keys[i.ProgramIdIndex] == BubblegumV2.NoopProgramId.Key)
            .Select(i => Solnet.Wallet.Utilities.Encoders.Base58.DecodeData(i.Data))
            .ToList();
    }

    private static T Read<T>(RequestResult<T> response, string what) =>
        response.WasSuccessful ? response.Result
            : throw new InvalidOperationException($"Solana RPC could not {what}: {response.Reason}");
}

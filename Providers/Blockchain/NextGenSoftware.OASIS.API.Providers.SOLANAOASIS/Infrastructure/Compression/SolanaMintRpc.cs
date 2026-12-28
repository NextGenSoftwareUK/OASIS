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
    /// <summary>Whether the node knows the signature, and the slot it had reached when it answered.</summary>
    Task<(bool Found, bool Finalized, string Error, ulong Slot)> GetSignatureStatusAsync(string signature);
    Task<(ulong Height, ulong Slot)> GetFinalizedBlockAsync();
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
        if (response.WasSuccessful || !response.WasHttpRequestSuccessful)
            return null;
        return SolanaPreflight.IsRejection(true, response.ServerErrorCode, response.Reason)
            ? SolanaPreflight.RejectedBeforeSending + response.Reason
            : response.Reason;
    }

    public async Task<(bool Found, bool Finalized, string Error, ulong Slot)> GetSignatureStatusAsync(string signature)
    {
        var response = Read(await client.GetSignatureStatusesAsync(new List<string> { signature }, true), "read the transaction status");
        var status = response.Value?.FirstOrDefault();
        return (status != null, status?.ConfirmationStatus == "finalized", status?.Error?.Type.ToString(), response.Context.Slot);
    }

    public async Task<(ulong Height, ulong Slot)> GetFinalizedBlockAsync()
    {
        var epoch = Read(await client.GetEpochInfoAsync(Commitment.Finalized), "read the finalized block");
        return (epoch.BlockHeight, epoch.AbsoluteSlot);
    }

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

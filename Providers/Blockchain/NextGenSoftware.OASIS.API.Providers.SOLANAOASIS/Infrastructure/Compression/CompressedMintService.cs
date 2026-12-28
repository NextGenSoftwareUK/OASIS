using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Solnet.Rpc.Builders;
using Solnet.Rpc.Types;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;

public sealed record CompressedMintResult(string Signature, string AssetId, string MerkleTree, ulong LeafIndex, string Recipient, string Warning);

/// <summary>What the chain says about a signed transaction recorded earlier.</summary>
public enum RecordedMintState { Succeeded, NeverLanded, Failed, Unknown }

/// <summary>
/// Compressed mints. The signed transaction is journalled before it is sent, and a new one is only signed once the
/// recorded one can no longer land, so no retry mints twice.
/// </summary>
public sealed class CompressedMintService(ISolanaMintRpc rpc, Account payer, Func<SolanaOASISSettings> settings)
{
    public const double NearlyFull = 0.9;
    public const string ReconcileErrorCode = "SOLANA_COMPRESSED_MINT_UNCONFIRMED";
    private const uint ComputeUnitLimit = 200_000;
    private const ushort DefaultSellerFeeBasisPoints = 500;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan ConfirmTimeout { get; init; } = TimeSpan.FromSeconds(90);

    /// <summary>The configured tree with room, or the next one once it is full, with a warning from 90%.</summary>
    public async Task<(string Tree, string Warning)> SelectTreeAsync()
    {
        var configured = settings();
        if (string.IsNullOrWhiteSpace(configured?.MerkleTree) || string.IsNullOrWhiteSpace(configured.CoreCollection))
            throw new InvalidOperationException("Compressed NFTs are not set up: SOLANAOASIS MerkleTree and CoreCollection must be set in the DNA (see Scripts/Solana/cnft).");

        foreach (var tree in new[] { configured.MerkleTree, configured.NextMerkleTree }.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            var (capacity, minted) = BubblegumV2.ReadTreeConfig(await rpc.GetAccountDataAsync(BubblegumV2.TreeConfigAddress(new PublicKey(tree))));
            if (minted >= capacity) continue;

            var warning = minted >= capacity * NearlyFull
                ? $"Compressed NFT tree {tree} is nearly full ({minted} of {capacity}). Create the next tree with Scripts/Solana/cnft and set SOLANAOASIS NextMerkleTree."
                : tree != configured.MerkleTree
                    ? $"Compressed NFT tree {configured.MerkleTree} is full; minting into NextMerkleTree {tree}. Move it to MerkleTree and create another."
                    : null;
            return (tree, warning);
        }

        throw new InvalidOperationException("The compressed NFT tree is full and there is no NextMerkleTree with room. Nothing was minted.");
    }

    public async Task<OASISResult<CompressedMintResult>> MintAsync(IMintWeb3NFTRequest request)
    {
        var journal = request.MintJournal;
        if (journal == null)
            return Error("A compressed mint needs a mint journal (NFTManager provides it). Nothing was sent.");
        if (request.RoyaltyPercentage is < 0 or > 100)
            return Error("NFT royalty percentage must be between 0 and 100 inclusive. Nothing was sent.");
        if (Address(request.SendToAddressAfterMinting) is not PublicKey recipient)
            return Error(string.IsNullOrWhiteSpace(request.SendToAddressAfterMinting)
                ? "A compressed mint needs the recipient's address (SendToAddressAfterMinting). Nothing was sent."
                : $"'{request.SendToAddressAfterMinting}' is not a Solana address. Nothing was sent.");

        NftMintAttempt attempt = journal.PriorAttempt;
        string warning = null;
        if (attempt != null)
        {
            switch (await SettleAsync(rpc, attempt, PollInterval, ConfirmTimeout))
            {
                case RecordedMintState.Succeeded:
                    return await ResultAsync(attempt, null);
                case RecordedMintState.Unknown:
                    return Unconfirmed($"The compressed mint {attempt.Signature} is not finalized yet, so its outcome is unknown. Reconcile it before retrying; it is not minted again.");
                default:
                    attempt = null;     // it failed, or its blockhash expired without it landing
                    break;
            }
        }

        var (tree, treeWarning) = await SelectTreeAsync();
        warning = treeWarning;
        var blockhash = await rpc.GetLatestBlockhashAsync();
        var builder = new TransactionBuilder().SetRecentBlockHash(blockhash.Blockhash).SetFeePayer(payer);
        if (settings().PriorityFeeMicroLamports > 0)
        {
            builder.AddInstruction(BubblegumV2.ComputeUnitLimit(ComputeUnitLimit));
            builder.AddInstruction(BubblegumV2.ComputeUnitPrice(settings().PriorityFeeMicroLamports));
        }
        var signed = builder.AddInstruction(BubblegumV2.MintV2(new PublicKey(tree), payer.PublicKey, recipient,
                new PublicKey(settings().CoreCollection), request.Title, request.Symbol, request.JSONMetaDataURL,
                request.RoyaltyPercentage is int royalty ? (ushort)(royalty * 100) : DefaultSellerFeeBasisPoints,
                request.FreezeMetadata != true))
            .Build(payer);

        attempt = new NftMintAttempt
        {
            // The first signature of the wire format: one count byte, then 64 bytes.
            Signature = Solnet.Wallet.Utilities.Encoders.Base58.EncodeData(signed.AsSpan(1, 64).ToArray()),
            SignedTransactionBase64 = Convert.ToBase64String(signed),
            LastValidBlockHeight = blockhash.LastValidBlockHeight,
            MerkleTreeAddress = tree,
            RecipientAddress = recipient.Key
        };
        var recorded = await journal.RecordSignedAsync(attempt);
        if (recorded.IsError)
            return Error($"The signed mint could not be recorded, so it was not sent. {recorded.Message}");

        var rejection = await rpc.SendAsync(signed);
        if (rejection != null)
        {
            var refused = Error($"Compressed mint was not accepted: {rejection} Transaction: {attempt.Signature}.");
            // Refused in preflight means never sent. Any other refusal is only final once the blockhash expires, which the
            // next attempt checks.
            if (rejection.StartsWith(SolanaPreflight.RejectedBeforeSending, StringComparison.Ordinal))
            {
                SolanaPreflight.AlertIfWalletTooLow(payer.PublicKey.Key, rejection);
                refused.ErrorCode = NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.NftMintErrorCodes.NothingSent;
            }
            return refused;
        }
        return await ConfirmAsync(attempt, warning);
    }

    /// <summary>
    /// Decides a recorded mint before anything new is signed (compressed and normal mints alike). An undecided one is sent
    /// again, byte for byte, which can only ever execute once. Failed or NeverLanded mean it is safe to sign a new one.
    /// </summary>
    public static async Task<RecordedMintState> SettleAsync(ISolanaMintRpc rpc, NftMintAttempt attempt, TimeSpan pollInterval, TimeSpan timeout)
    {
        var state = await CheckAsync(rpc, attempt.Signature, attempt.LastValidBlockHeight);
        if (state != RecordedMintState.Unknown) return state;
        await rpc.SendAsync(Convert.FromBase64String(attempt.SignedTransactionBase64));
        return await ConfirmAsync(rpc, attempt.Signature, attempt.LastValidBlockHeight, pollInterval, timeout);
    }

    public Task<RecordedMintState> CheckAsync(NftMintAttempt attempt) =>
        CheckAsync(rpc, attempt.Signature, attempt.LastValidBlockHeight);

    /// <summary>
    /// What became of a signed transaction. It is only "never landed" when the node answering for the signature has
    /// reached the finalized slot at which its blockhash had already expired, so neither a race nor a node that is
    /// behind can make a landed transaction look absent.
    /// </summary>
    public static async Task<RecordedMintState> CheckAsync(ISolanaMintRpc rpc, string signature, ulong lastValidBlockHeight)
    {
        var (height, slot) = await rpc.GetFinalizedBlockAsync();
        var status = await rpc.GetSignatureStatusAsync(signature);
        if (!status.Found)
            return height > lastValidBlockHeight && status.Slot >= slot ? RecordedMintState.NeverLanded : RecordedMintState.Unknown;
        if (!status.Finalized) return RecordedMintState.Unknown;
        return status.Error == null ? RecordedMintState.Succeeded : RecordedMintState.Failed;
    }

    /// <summary>Waits for a sent transaction's outcome. A read that fails is tried again; it never decides anything.</summary>
    public static async Task<RecordedMintState> ConfirmAsync(ISolanaMintRpc rpc, string signature, ulong lastValidBlockHeight,
        TimeSpan pollInterval, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        do
        {
            try
            {
                var state = await CheckAsync(rpc, signature, lastValidBlockHeight);
                if (state != RecordedMintState.Unknown) return state;
            }
            catch (Exception e) when (e is InvalidOperationException or System.Net.Http.HttpRequestException or TaskCanceledException)
            {
            }
            await Task.Delay(pollInterval);
        } while (DateTime.UtcNow < deadline);
        return RecordedMintState.Unknown;
    }

    private async Task<OASISResult<CompressedMintResult>> ConfirmAsync(NftMintAttempt attempt, string warning)
    {
        switch (await ConfirmAsync(rpc, attempt.Signature, attempt.LastValidBlockHeight, PollInterval, ConfirmTimeout))
        {
            case RecordedMintState.Succeeded: return await ResultAsync(attempt, warning);
            case RecordedMintState.Failed: return Error($"The compressed mint transaction {attempt.Signature} failed on chain. Nothing was minted.");
            case RecordedMintState.NeverLanded: return Error($"The compressed mint transaction {attempt.Signature} expired without landing. Nothing was minted.");
            default: return Unconfirmed($"The compressed mint {attempt.Signature} is not finalized yet, so its outcome is unknown. Reconcile it before retrying; it is not minted again.");
        }
    }

    private static PublicKey Address(string address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        try
        {
            var key = new PublicKey(address);
            return key.KeyBytes.Length == 32 && key.IsValid() ? key : null;
        }
        catch (Exception e) when (e is ArgumentException or FormatException)
        {
            return null;
        }
    }

    private async Task<OASISResult<CompressedMintResult>> ResultAsync(NftMintAttempt attempt, string warning)
    {
        var tree = new PublicKey(attempt.MerkleTreeAddress);
        foreach (var data in await rpc.GetNoopInstructionDataAsync(attempt.Signature))
            if (BubblegumV2.ReadLeafEvent(data, tree) is var (assetId, leafIndex))
                return new OASISResult<CompressedMintResult>(new CompressedMintResult(attempt.Signature, assetId.Key,
                    attempt.MerkleTreeAddress, leafIndex, attempt.RecipientAddress, warning)) { IsSaved = true };

        return Unconfirmed($"The compressed mint {attempt.Signature} succeeded but its leaf event could not be read yet. Retry with the same idempotency key to read it; it is not minted again.");
    }

    private static OASISResult<CompressedMintResult> Error(string message) => new() { IsError = true, Message = message };
    private static OASISResult<CompressedMintResult> Unconfirmed(string message) => new() { IsError = true, ErrorCode = ReconcileErrorCode, Message = message };
}

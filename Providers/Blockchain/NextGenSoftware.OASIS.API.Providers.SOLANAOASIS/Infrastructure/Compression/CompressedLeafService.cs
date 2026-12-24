using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Solnet.Rpc.Builders;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;

/// <summary>
/// Transfer and burn of a compressed NFT by its owner. The owner is read before every send, and another transaction
/// is only signed once the previous one is known not to have happened. A leaf can only be moved or burnt once by the
/// same owner, so a second transaction can never do it twice.
/// </summary>
public sealed class CompressedLeafService(ISolanaMintRpc rpc, DasClient das, Func<SolanaOASISSettings> settings)
{
    public const string UnconfirmedErrorCode = "SOLANA_COMPRESSED_TRANSACTION_UNCONFIRMED";
    public const int MaxAttempts = 5;
    private const uint ComputeUnitLimit = 200_000;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan ConfirmTimeout { get; init; } = TimeSpan.FromSeconds(90);

    /// <summary>The signature of the transfer.</summary>
    public Task<OASISResult<string>> TransferAsync(string assetId, Account owner, PublicKey newOwner) =>
        RunAsync(assetId, owner, newOwner ?? throw new ArgumentNullException(nameof(newOwner)));

    /// <summary>The signature of the burn. Only ever run for an explicit burn request.</summary>
    public Task<OASISResult<string>> BurnAsync(string assetId, Account owner) => RunAsync(assetId, owner, null);

    private async Task<OASISResult<string>> RunAsync(string assetId, Account owner, PublicKey newOwner)
    {
        var what = newOwner == null ? "burn" : "transfer";
        string problem = null, previous = null;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (attempt > 1) await Task.Delay(RetryDelay);

            DasAsset asset;
            CompressedLeaf leaf;
            try
            {
                asset = await das.GetAssetAsync(assetId);
                if (previous != null && Done(asset, newOwner))
                    return Success(previous);
                if (!asset.Compressed)
                    return Error($"{assetId} is not a compressed NFT. Nothing was sent.");
                if (asset.Burnt)
                    return Error($"Compressed NFT {assetId} is already burnt. Nothing was sent.");
                if (asset.Owner != owner.PublicKey.Key)
                    return Error($"Compressed NFT {assetId} is owned by {asset.Owner}, not by the signer {owner.PublicKey.Key}. Nothing was sent.");
                leaf = await LeafAsync(asset);
            }
            catch (Exception e)
            {
                // A node that has just minted can be ahead of the index, so a failed read is tried again.
                problem = e.Message;
                continue;
            }

            var blockhash = await rpc.GetLatestBlockhashAsync();
            var builder = new TransactionBuilder().SetRecentBlockHash(blockhash.Blockhash).SetFeePayer(owner);
            if (settings()?.PriorityFeeMicroLamports > 0)
            {
                builder.AddInstruction(BubblegumV2.ComputeUnitLimit(ComputeUnitLimit));
                builder.AddInstruction(BubblegumV2.ComputeUnitPrice(settings().PriorityFeeMicroLamports));
            }
            var signed = builder.AddInstruction(newOwner == null
                    ? BubblegumV2.BurnV2(leaf, owner.PublicKey)
                    : BubblegumV2.TransferV2(leaf, owner.PublicKey, newOwner))
                .Build(owner);
            var signature = Solnet.Wallet.Utilities.Encoders.Base58.EncodeData(signed, 1, 64);

            var rejection = await rpc.SendAsync(signed);
            if (rejection != null)
            {
                // Refused before it was forwarded, typically because the tree moved and the proof is stale.
                problem = rejection;
                continue;
            }

            switch (await ConfirmAsync(signature, blockhash.LastValidBlockHeight))
            {
                case RecordedMintState.Succeeded:
                    return Success(signature);
                case RecordedMintState.Failed:
                    problem = $"transaction {signature} failed on chain";
                    previous = signature;
                    continue;
                case RecordedMintState.NeverLanded:
                    problem = $"transaction {signature} expired without landing";
                    previous = signature;
                    continue;
                default:
                    try
                    {
                        if (Done(await das.GetAssetAsync(assetId), newOwner))
                            return Success(signature);
                    }
                    catch (Exception e)
                    {
                        problem = e.Message;
                    }
                    return new OASISResult<string> { IsError = true, ErrorCode = UnconfirmedErrorCode,
                        Message = $"The compressed NFT {what} {signature} of {assetId} is not finalized yet, so its outcome is unknown. Nothing else was sent; check the owner before retrying." };
            }
        }

        return Error($"Compressed NFT {what} of {assetId} was not done after {MaxAttempts} attempts: {problem}");
    }

    private static bool Done(DasAsset asset, PublicKey newOwner) =>
        newOwner == null ? asset.Burnt : asset.Owner == newOwner.Key;

    private async Task<CompressedLeaf> LeafAsync(DasAsset asset)
    {
        var proof = await das.GetAssetProofAsync(asset.Id);
        var tree = new PublicKey(proof.TreeId);
        if (BubblegumV2.AssetId(tree, asset.LeafIndex).Key != asset.Id)
            throw new InvalidOperationException("The DAS answer names a different tree or leaf from this asset.");
        var canopy = BubblegumV2.CanopyDepth(await rpc.GetAccountDataAsync(tree));
        return new CompressedLeaf(tree,
            string.IsNullOrWhiteSpace(asset.CoreCollection) ? null : new PublicKey(asset.CoreCollection),
            Hash(proof.Root), Hash(asset.DataHash), Hash(asset.CreatorHash),
            string.IsNullOrWhiteSpace(asset.AssetDataHash) ? null : Hash(asset.AssetDataHash),
            asset.Flags, asset.LeafIndex, checked((uint)(proof.NodeIndex - (1UL << proof.Proof.Length))),
            proof.Proof.Take(Math.Max(0, proof.Proof.Length - canopy)).Select(node => new PublicKey(node)).ToList());
    }

    private static byte[] Hash(string base58) =>
        string.IsNullOrWhiteSpace(base58) ? throw new InvalidOperationException("The DAS answer lacks a leaf hash.") : new PublicKey(base58).KeyBytes;

    /// <summary>Reads the block height before the status, so "not found after expiry" cannot be a race.</summary>
    private async Task<RecordedMintState> ConfirmAsync(string signature, ulong lastValidBlockHeight)
    {
        var deadline = DateTime.UtcNow + ConfirmTimeout;
        do
        {
            var height = await rpc.GetFinalizedBlockHeightAsync();
            var status = await rpc.GetSignatureStatusAsync(signature);
            if (status == null && height > lastValidBlockHeight) return RecordedMintState.NeverLanded;
            if (status is { Finalized: true }) return status.Value.Error == null ? RecordedMintState.Succeeded : RecordedMintState.Failed;
            await Task.Delay(PollInterval);
        } while (DateTime.UtcNow < deadline);
        return RecordedMintState.Unknown;
    }

    private static OASISResult<string> Success(string signature) => new(signature) { IsSaved = true };
    private static OASISResult<string> Error(string message) => new() { IsError = true, Message = message };
}

using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;
using NextGenSoftware.OASIS.Common;
using Solnet.Rpc;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.Providers.TestHarnessSupport;

/// <summary>
/// The two limits of compressed mints on a local validator: a tree that fills up (two trees of 8 leaves), and a signed
/// mint that never reaches the node and is only signed again once its blockhash has expired.
/// </summary>
public static class CompressedNftLimits
{
    private const int Capacity = 8;

    public static async Task FullTreeAsync()
    {
        var rpc = Required("OASIS_CNFT_RPC");
        var settings = new SolanaOASISSettings
        {
            MerkleTree = Required("OASIS_CNFT_SMALL_TREE"), CoreCollection = Required("OASIS_CNFT_COLLECTION")
        };
        var next = Required("OASIS_CNFT_SMALL_TREE_NEXT");
        var service = Service(new SolanaMintRpc(ClientFactory.GetClient(rpc)), settings, TimeSpan.FromSeconds(90));

        for (var i = 0; i < Capacity; i++)
        {
            var minted = Check(await service.MintAsync(Mint()), $"mint {i + 1} of {Capacity}");
            if (minted.Result.MerkleTree != settings.MerkleTree || minted.Result.LeafIndex != (ulong)i)
                throw new InvalidOperationException($"Mint {i + 1} went to leaf {minted.Result.LeafIndex} of {minted.Result.MerkleTree}.");
        }

        var refused = false;
        try { await service.MintAsync(Mint()); }
        catch (InvalidOperationException e) when (e.Message.Contains("tree is full")) { refused = true; }
        if (!refused) throw new InvalidOperationException("A mint into a full tree with no next tree must be refused.");

        settings.NextMerkleTree = next;
        var rolled = Check(await service.MintAsync(Mint()), "mint after rollover");
        if (rolled.Result.MerkleTree != next || rolled.Result.Warning?.Contains("is full") != true)
            throw new InvalidOperationException($"The mint did not move to the next tree with a warning: {rolled.Result.MerkleTree}.");
    }

    public static async Task ExpiredMintIsSignedAgainAsync()
    {
        var rpc = Required("OASIS_CNFT_RPC");
        var settings = new SolanaOASISSettings
        {
            MerkleTree = Required("OASIS_CNFT_TREE"), CoreCollection = Required("OASIS_CNFT_COLLECTION")
        };
        var node = new SolanaMintRpc(ClientFactory.GetClient(rpc));
        var tree = BubblegumV2.TreeConfigAddress(new PublicKey(settings.MerkleTree));
        var before = BubblegumV2.ReadTreeConfig(await node.GetAccountDataAsync(tree)).Minted;

        var request = Mint();
        var journal = (Journal)request.MintJournal;
        var lost = await Service(new DroppingRpc(node), settings, TimeSpan.Zero).MintAsync(request);
        if (lost.ErrorCode != CompressedMintService.ReconcileErrorCode)
            throw new InvalidOperationException($"A mint that never reached the node must say its outcome is unknown: {lost.Message}");
        var first = journal.PriorAttempt;

        var service = Service(node, settings, TimeSpan.FromSeconds(90));
        var deadline = DateTime.UtcNow.AddMinutes(4);
        while (await service.CheckAsync(first) != RecordedMintState.NeverLanded)
        {
            if (DateTime.UtcNow > deadline) throw new InvalidOperationException("The dropped mint's blockhash did not expire.");
            await Task.Delay(2000);
        }

        var minted = Check(await service.MintAsync(request), "mint after expiry");
        var after = BubblegumV2.ReadTreeConfig(await node.GetAccountDataAsync(tree)).Minted;
        if (minted.Result.Signature == first.Signature || after != before + 1)
            throw new InvalidOperationException($"After expiry exactly one newly signed mint was expected; the tree went {before} to {after}.");
    }

    private static CompressedMintService Service(ISolanaMintRpc node, SolanaOASISSettings settings, TimeSpan confirm) =>
        new(node, new Account(Required("OASIS_CNFT_PRIVATE_KEY"), Required("OASIS_CNFT_PUBLIC_KEY")), () => settings) { ConfirmTimeout = confirm };

    private static MintWeb3NFTRequest Mint() => new()
    {
        Title = "OASIS compressed NFT", Symbol = "OASISNFT", JSONMetaDataURL = "https://example.invalid/n.json",
        SendToAddressAfterMinting = new Account().PublicKey.Key, Compressed = true, MintJournal = new Journal()
    };

    private static OASISResult<T> Check<T>(OASISResult<T> result, string what) =>
        result.IsError ? throw new InvalidOperationException($"Compressed NFT {what} failed: {result.Message}") : result;

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is required.");

    /// <summary>The real node, except that a sent transaction is lost on the way.</summary>
    private sealed class DroppingRpc(ISolanaMintRpc node) : ISolanaMintRpc
    {
        public Task<byte[]> GetAccountDataAsync(PublicKey account) => node.GetAccountDataAsync(account);
        public Task<bool> AccountExistsAsync(PublicKey account) => node.AccountExistsAsync(account);
        public Task<(string Blockhash, ulong LastValidBlockHeight)> GetLatestBlockhashAsync() => node.GetLatestBlockhashAsync();
        public Task<string> SendAsync(byte[] transaction) => Task.FromResult<string>(null);
        public Task<(bool Found, bool Finalized, string Error, ulong Slot)> GetSignatureStatusAsync(string signature) => node.GetSignatureStatusAsync(signature);
        public Task<(ulong Height, ulong Slot)> GetFinalizedBlockAsync() => node.GetFinalizedBlockAsync();
        public Task<System.Collections.Generic.IReadOnlyList<byte[]>> GetNoopInstructionDataAsync(string signature) => node.GetNoopInstructionDataAsync(signature);
    }

    private sealed class Journal : INftMintJournal
    {
        public NftMintAttempt PriorAttempt { get; private set; }

        public Task<OASISResult<bool>> RecordSignedAsync(NftMintAttempt attempt)
        {
            PriorAttempt = attempt;
            return Task.FromResult(new OASISResult<bool>(true));
        }
    }
}

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;
using NextGenSoftware.OASIS.Common;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.UnitTests;

[TestClass]
public class SolanaCompressedNftTests
{
    /// <summary>Written by Scripts/Solana/cnft/generate-fixtures.mjs from the official Metaplex SDK.</summary>
    private static readonly JsonElement Fixtures = JsonDocument.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "bubblegum-v2.json"))).RootElement;

    private static PublicKey Key(string name) => new(Fixtures.GetProperty("keys").GetProperty(name).GetString()!);

    [TestMethod]
    public void MintV2MatchesTheOfficialSdkByteForByte()
    {
        foreach (var fixture in Fixtures.GetProperty("mints").EnumerateArray())
        {
            var args = fixture.GetProperty("args");
            var instruction = BubblegumV2.MintV2(Key("merkleTree"), Key("payer"), Key("recipient"), Key("collection"),
                args.GetProperty("name").GetString(), args.GetProperty("symbol").GetString(), args.GetProperty("uri").GetString(),
                args.GetProperty("fee").GetUInt16(), args.GetProperty("mutable").GetBoolean());

            Assert.AreEqual(fixture.GetProperty("data").GetString(), Convert.ToHexString(instruction.Data).ToLowerInvariant());
            Assert.AreEqual(fixture.GetProperty("programId").GetString(), new PublicKey(instruction.ProgramId).Key);
            var expected = fixture.GetProperty("accounts").EnumerateArray().Select(a => (a.GetProperty("pubkey").GetString(),
                a.GetProperty("signer").GetBoolean(), a.GetProperty("writable").GetBoolean())).ToList();
            CollectionAssert.AreEqual(expected, instruction.Keys.Select(k => ((string?)k.PublicKey, k.IsSigner, k.IsWritable)).ToList());
        }
    }

    [TestMethod]
    public void AddressesLeafEventAndTreeConfigMatchTheSdk()
    {
        var tree = Key("merkleTree");
        Assert.AreEqual(Fixtures.GetProperty("treeConfigPda").GetString(), BubblegumV2.TreeConfigAddress(tree).Key);
        var leaf = Fixtures.GetProperty("leaf");
        var assetId = leaf.GetProperty("assetId").GetString();
        Assert.AreEqual(assetId, BubblegumV2.AssetId(tree, 7).Key);

        var read = BubblegumV2.ReadLeafEvent(LeafEvent(), tree);
        Assert.AreEqual((assetId, 7UL), (read!.Value.AssetId.Key, read.Value.LeafIndex));
        Assert.IsNull(BubblegumV2.ReadLeafEvent(LeafEvent(), Key("collection")), "another tree's event");
        Assert.IsNull(BubblegumV2.ReadLeafEvent(new byte[40], tree));

        Assert.AreEqual((262144UL, 235930UL),
            BubblegumV2.ReadTreeConfig(Convert.FromHexString(Fixtures.GetProperty("treeConfigAccount").GetString()!)));
    }

    [TestMethod]
    public void ComputeBudgetInstructionsMatchTheSdk()
    {
        var expected = Fixtures.GetProperty("computeBudget");
        Assert.AreEqual(expected.GetProperty("limit").GetString(), Convert.ToHexString(BubblegumV2.ComputeUnitLimit(200_000).Data).ToLowerInvariant());
        Assert.AreEqual(expected.GetProperty("price").GetString(), Convert.ToHexString(BubblegumV2.ComputeUnitPrice(10_000).Data).ToLowerInvariant());
    }

    [TestMethod]
    public async Task TreeSelectionWarnsFrom90PercentAndMovesToTheNextTreeWhenFull()
    {
        var rpc = new Rpc();
        var settings = Settings();
        var service = Service(rpc, settings);
        rpc.Trees[settings.MerkleTree] = (100, 89);
        Assert.AreEqual((settings.MerkleTree, (string?)null), await service.SelectTreeAsync());

        rpc.Trees[settings.MerkleTree] = (100, 90);
        StringAssert.Contains((await service.SelectTreeAsync()).Warning, "nearly full");

        rpc.Trees[settings.MerkleTree] = (100, 100);
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => service.SelectTreeAsync());

        settings.NextMerkleTree = new Account().PublicKey.Key;
        rpc.Trees[settings.NextMerkleTree] = (100, 0);
        var next = await service.SelectTreeAsync();
        Assert.AreEqual(settings.NextMerkleTree, next.Tree);
        StringAssert.Contains(next.Warning, "is full");

        settings.MerkleTree = "";
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => service.SelectTreeAsync());
    }

    [TestMethod]
    public async Task AMintIsRecordedBeforeItIsSentAndReturnsTheAsset()
    {
        var (rpc, journal, service, request) = Setup();
        var result = await service.MintAsync(request);

        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(Fixtures.GetProperty("leaf").GetProperty("assetId").GetString(), result.Result.AssetId);
        Assert.AreEqual(1, rpc.Sent.Count);
        Assert.AreEqual(journal.Attempt!.SignedTransactionBase64, Convert.ToBase64String(rpc.Sent[0]));
        Assert.AreEqual(Solnet.Rpc.Models.Transaction.Deserialize(rpc.Sent[0]).Signatures[0].Signature.Length, 64);
        Assert.AreEqual(result.Result.Signature, journal.Attempt.Signature);
    }

    [TestMethod]
    public async Task NothingIsSentWhenTheAttemptCannotBeRecorded()
    {
        var (rpc, journal, service, request) = Setup();
        journal.Refuse = true;
        Assert.IsTrue((await service.MintAsync(request)).IsError);
        Assert.AreEqual(0, rpc.Sent.Count);
    }

    [TestMethod]
    public async Task ARetryNeverMintsTwice()
    {
        var (rpc, journal, service, request) = Setup();
        rpc.Status = null;                                  // the reply is lost and the chain does not know it yet
        var first = await service.MintAsync(request);
        Assert.AreEqual(CompressedMintService.ReconcileErrorCode, first.ErrorCode, first.Message);
        var signature = journal.Attempt!.Signature;

        var second = await service.MintAsync(request);      // still within its blockhash: the same bytes again
        Assert.AreEqual(CompressedMintService.ReconcileErrorCode, second.ErrorCode);
        Assert.AreEqual(signature, journal.Attempt.Signature);
        CollectionAssert.AreEqual(rpc.Sent[0], rpc.Sent[1]);

        rpc.Status = (true, null);                          // it landed
        var sends = rpc.Sent.Count;
        var third = await service.MintAsync(request);
        Assert.AreEqual(signature, third.Result.Signature);
        Assert.AreEqual(sends, rpc.Sent.Count);
    }

    [TestMethod]
    public async Task OnlyAnAttemptThatCanNoLongerLandIsSignedAgain()
    {
        var (rpc, journal, service, request) = Setup();
        rpc.Status = null;
        await service.MintAsync(request);
        var first = journal.Attempt!;

        rpc.Height = first.LastValidBlockHeight + 1;        // expired without landing
        Assert.AreEqual(RecordedMintState.NeverLanded, await service.CheckAsync(first));
        rpc.Blockhash = new Account().PublicKey.Key;
        await service.MintAsync(request);
        Assert.AreNotEqual(first.Signature, journal.Attempt!.Signature);

        rpc.Status = (false, null);
        Assert.AreEqual(RecordedMintState.Unknown, await service.CheckAsync(first), "seen but not finalized");
        rpc.Status = (true, "InstructionError");
        Assert.AreEqual(RecordedMintState.Failed, await service.CheckAsync(first));
    }

    [TestMethod]
    public void CompressedIsTheDefaultOnlyForSolanaOnceATreeIsConfigured()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings { SolanaOASIS = new SolanaOASISSettings() } } };
        bool Resolve(bool? requested, ProviderType provider, string? collection = null) =>
            NftCompression.ResolveCompressed(requested, provider, collection, dna);

        Assert.IsFalse(Resolve(null, ProviderType.SolanaOASIS), "no tree yet");
        Assert.IsTrue(Resolve(true, ProviderType.SolanaOASIS), "an explicit choice stands, and fails without a tree");
        dna.OASIS.StorageProviders.SolanaOASIS.MerkleTree = "tree";
        dna.OASIS.StorageProviders.SolanaOASIS.CoreCollection = "core";
        Assert.IsTrue(Resolve(null, ProviderType.SolanaOASIS));
        Assert.IsTrue(Resolve(null, ProviderType.SolanaOASIS, "core"));
        Assert.IsFalse(Resolve(null, ProviderType.SolanaOASIS, "legacy"));
        Assert.IsFalse(Resolve(false, ProviderType.SolanaOASIS));
        Assert.IsFalse(Resolve(null, ProviderType.EthereumOASIS));
    }

    [TestMethod]
    public void DasAssetIsParsedAndItsErrorsAreReported()
    {
        var asset = DasClient.Parse("""
            {"result":{"id":"A","content":{"json_uri":"https://example.invalid/a.json","metadata":{"name":"N","symbol":"S"}},
            "compression":{"compressed":true,"tree":"T","leaf_id":7},"ownership":{"owner":"O"},"royalty":{"basis_points":500}}}
            """);
        Assert.AreEqual(new DasAsset("A", true, "N", "S", "https://example.invalid/a.json", "O", "T", 7, 500), asset);
        var error = Assert.ThrowsException<InvalidOperationException>(() => DasClient.Parse("""{"error":{"message":"Asset Not Found"}}"""));
        StringAssert.Contains(error.Message, "Asset Not Found");
    }

    private static byte[] LeafEvent() => new byte[8].Concat(Convert.FromHexString(Fixtures.GetProperty("leaf").GetProperty("schema").GetString()!)).ToArray();

    private static SolanaOASISSettings Settings() => new() { MerkleTree = Key("merkleTree").Key, CoreCollection = Key("collection").Key };

    private static CompressedMintService Service(Rpc rpc, SolanaOASISSettings settings) =>
        new(rpc, new Account(), () => settings) { PollInterval = TimeSpan.Zero, ConfirmTimeout = TimeSpan.Zero };

    private static (Rpc, Journal, CompressedMintService, MintWeb3NFTRequest) Setup()
    {
        var rpc = new Rpc();
        var settings = Settings();
        rpc.Trees[settings.MerkleTree] = (262144, 7);
        var journal = new Journal();
        return (rpc, journal, Service(rpc, settings), new MintWeb3NFTRequest
        {
            Title = "N", Symbol = "S", JSONMetaDataURL = "https://example.invalid/n.json", Compressed = true, MintJournal = journal
        });
    }

    private sealed class Journal : INftMintJournal
    {
        public NftMintAttempt? Attempt;
        public bool Refuse;
        public NftMintAttempt PriorAttempt => Attempt!;

        public Task<OASISResult<bool>> RecordSignedAsync(NftMintAttempt attempt)
        {
            if (!Refuse) Attempt = attempt;
            return Task.FromResult(new OASISResult<bool>(!Refuse) { IsError = Refuse });
        }
    }

    private sealed class Rpc : ISolanaMintRpc
    {
        public readonly Dictionary<string, (ulong Capacity, ulong Minted)> Trees = new();
        public readonly List<byte[]> Sent = new();
        public (bool Finalized, string? Error)? Status = (true, null);
        public ulong Height = 100;
        public string Blockhash = new Account().PublicKey.Key;

        public Task<byte[]> GetAccountDataAsync(PublicKey account)
        {
            var tree = Trees.Single(t => BubblegumV2.TreeConfigAddress(new PublicKey(t.Key)).Key == account.Key).Value;
            var data = new byte[96];
            BitConverter.GetBytes(tree.Capacity).CopyTo(data, 72);
            BitConverter.GetBytes(tree.Minted).CopyTo(data, 80);
            return Task.FromResult(data);
        }

        public Task<(string Blockhash, ulong LastValidBlockHeight)> GetLatestBlockhashAsync() => Task.FromResult((Blockhash, Height + 150));
        public Task<string> SendAsync(byte[] transaction) { Sent.Add(transaction); return Task.FromResult<string>(null!); }
        public Task<(bool Finalized, string Error)?> GetSignatureStatusAsync(string signature) => Task.FromResult<(bool, string)?>(Status!);
        public Task<ulong> GetFinalizedBlockHeightAsync() => Task.FromResult(Height);
        public Task<IReadOnlyList<byte[]>> GetNoopInstructionDataAsync(string signature) => Task.FromResult<IReadOnlyList<byte[]>>(new[] { LeafEvent() });
    }
}

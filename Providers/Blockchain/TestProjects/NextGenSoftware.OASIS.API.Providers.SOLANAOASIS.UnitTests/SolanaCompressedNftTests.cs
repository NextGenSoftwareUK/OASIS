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
public partial class SolanaCompressedNftTests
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

    [TestMethod]
    public void TransferAndBurnMatchTheOfficialSdkByteForByte()
    {
        var expected = Fixtures.GetProperty("leafInstructions");
        var proof = expected.GetProperty("proof").EnumerateArray().Select(p => new PublicKey(p.GetString()!)).ToList();
        static byte[] Fill(byte value) => Enumerable.Repeat(value, 32).ToArray();
        var leaf = new CompressedLeaf(Key("merkleTree"), Key("collection"), Fill(5), Fill(6), Fill(7), null, null, 7, 7, proof);

        foreach (var (name, instruction) in new[]
        {
            ("transfer", BubblegumV2.TransferV2(leaf, Key("payer"), Key("recipient"))),
            ("transferHashed", BubblegumV2.TransferV2(leaf with { AssetDataHash = Fill(8), Flags = 0 }, Key("payer"), Key("recipient"))),
            ("burn", BubblegumV2.BurnV2(leaf, Key("payer")))
        })
        {
            var sdk = expected.GetProperty(name);
            Assert.AreEqual(sdk.GetProperty("data").GetString(), Convert.ToHexString(instruction.Data).ToLowerInvariant(), name);
            var accounts = sdk.GetProperty("accounts").EnumerateArray().Select(a => (a.GetProperty("pubkey").GetString(),
                a.GetProperty("signer").GetBoolean(), a.GetProperty("writable").GetBoolean())).ToList();
            CollectionAssert.AreEqual(accounts, instruction.Keys.Select(k => ((string?)k.PublicKey, k.IsSigner, k.IsWritable)).ToList(), name);
        }

        Assert.AreEqual(10, BubblegumV2.CanopyDepth(TreeAccount()));
    }

    [TestMethod]
    public async Task ATransferSendsOnceWithTheProofTheCanopyLacks()
    {
        var world = new World();
        var result = await world.Service.TransferAsync(world.AssetId, world.Owner, world.Buyer);

        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(1, world.Rpc.Sent.Count);
        var accounts = Solnet.Rpc.Models.Message.Deserialize(Solnet.Rpc.Models.Transaction.Deserialize(world.Rpc.Sent[0]).CompileMessage()).AccountKeys;
        Assert.AreEqual(8, world.Proof.Count(node => accounts.Any(a => a.Key == node)), "18 levels less a canopy of 10");
    }

    [TestMethod]
    public async Task OnlyTheOwnerCanTransferOrBurnAndNothingIsSentOtherwise()
    {
        var world = new World();
        foreach (var result in new[]
        {
            await world.Service.TransferAsync(world.AssetId, new Account(), world.Buyer),
            await world.Service.BurnAsync(world.AssetId, new Account())
        })
        {
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, world.AssetId);
        }
        world.Burnt = true;
        Assert.IsTrue((await world.Service.BurnAsync(world.AssetId, world.Owner)).IsError);
        Assert.AreEqual(0, world.Rpc.Sent.Count);
    }

    [TestMethod]
    public async Task AStaleProofIsFetchedAgainAFixedNumberOfTimes()
    {
        var world = new World();
        world.Rpc.Rejections.Enqueue("root does not match");
        var result = await world.Service.TransferAsync(world.AssetId, world.Owner, world.Buyer);
        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual((2, 2), (world.Rpc.Sent.Count, world.ProofReads));

        world = new World();
        for (var i = 0; i < 20; i++) world.Rpc.Rejections.Enqueue("root does not match");
        result = await world.Service.TransferAsync(world.AssetId, world.Owner, world.Buyer);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(CompressedLeafService.MaxAttempts, world.Rpc.Sent.Count);
        StringAssert.Contains(result.Message, world.AssetId);
    }

    [TestMethod]
    public async Task AnUnknownOutcomeIsNeverSentAgain()
    {
        var world = new World();
        world.Rpc.Status = null;
        world.Rpc.OnSend = null;
        var result = await world.Service.TransferAsync(world.AssetId, world.Owner, world.Buyer);
        Assert.AreEqual(CompressedLeafService.UnconfirmedErrorCode, result.ErrorCode, result.Message);
        Assert.AreEqual(1, world.Rpc.Sent.Count);

        world = new World();                        // the index already shows it, but the status is not final
        world.Rpc.Status = (false, null);
        result = await world.Service.TransferAsync(world.AssetId, world.Owner, world.Buyer);
        Assert.AreEqual(CompressedLeafService.UnconfirmedErrorCode, result.ErrorCode, result.Message);
        Assert.AreEqual(1, world.Rpc.Sent.Count);

        world = new World();                        // the status cannot be read after the send
        world.Rpc.LoseReplies = true;
        result = await world.Service.BurnAsync(world.AssetId, world.Owner);
        Assert.AreEqual(CompressedLeafService.UnconfirmedErrorCode, result.ErrorCode, result.Message);
        Assert.AreEqual(1, world.Rpc.Sent.Count);
    }

    [TestMethod]
    public async Task AnExpiredSendIsOnlyRepeatedByANodeThatHasSeenTheExpiry()
    {
        var world = new World();                    // the answering node is behind the finalized slot
        world.Rpc.Status = null;
        world.Rpc.Height = 1_000;
        world.Rpc.StatusSlot = 0;
        world.Rpc.ExpireAtOnce = true;
        var result = await world.Service.TransferAsync(world.AssetId, world.Owner, world.Buyer);
        Assert.AreEqual(CompressedLeafService.UnconfirmedErrorCode, result.ErrorCode, result.Message);
        Assert.AreEqual(1, world.Rpc.Sent.Count);

        world = new World();                        // proven expired: a new transaction, at most MaxAttempts times
        world.Rpc.Status = null;
        world.Rpc.ExpireAtOnce = true;
        world.Rpc.OnSend = null;
        result = await world.Service.TransferAsync(world.AssetId, world.Owner, world.Buyer);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(CompressedLeafService.MaxAttempts, world.Rpc.Sent.Count);
    }

    [TestMethod]
    public async Task AMissingOrInvalidRecipientIsRefusedBeforeAnythingIsSent()
    {
        foreach (var address in new[] { null, "", "not-an-address", "0x52908400098527886E0F7030069857D2E4169EE7" })
        {
            var (rpc, journal, service, request) = Setup();
            request.SendToAddressAfterMinting = address;
            var result = await service.MintAsync(request);
            Assert.IsTrue(result.IsError, address);
            StringAssert.Contains(result.Message, "Nothing was sent");
            Assert.IsNull(journal.Attempt);
            Assert.AreEqual(0, rpc.Sent.Count);
        }
    }

    [TestMethod]
    public async Task AnAskedForCompressedMintNeverBecomesANormalOne()
    {
        var (rpc, journal, service, request) = Setup();
        rpc.Trees[Key("merkleTree").Key] = (100, 100);
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => service.MintAsync(request));
        Assert.IsNull(journal.Attempt);
        Assert.AreEqual(0, rpc.Sent.Count);
    }

    [TestMethod]
    public void NoTrackedDnaNamesATree()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "The OASIS.sln"))) root = root.Parent;
        Assert.IsNotNull(root, "repository root");
        var copies = new[] { "OASIS Architecture", "Providers", "ONODE", "Native EndPoint", "STAR ODK" }
            .Select(folder => Path.Combine(root!.FullName, folder)).Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "OASIS_DNA*.json", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains("node_modules"))
            .ToList();
        Assert.IsTrue(copies.Count > 10, "DNA copies found");
        foreach (var path in copies)
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(path), "\"(Next)?MerkleTree\"\\s*:\\s*\"[^\"]"), path);
    }

    private static byte[] TreeAccount()
    {
        var data = new byte[Fixtures.GetProperty("treeAccountSize").GetInt32()];
        data[0] = 1;
        BitConverter.GetBytes(64u).CopyTo(data, 2);
        BitConverter.GetBytes(18u).CopyTo(data, 6);
        return data;
    }

    /// <summary>A DAS answer for one leaf, over the real client; a sent transaction moves the leaf to the buyer.</summary>
    private sealed class World : HttpMessageHandler
    {
        public readonly Rpc Rpc = new();
        public readonly Account Owner = new();
        public readonly PublicKey Buyer = new Account().PublicKey;
        public readonly List<string> Proof = Enumerable.Range(0, 18).Select(_ => new Account().PublicKey.Key).ToList();
        public readonly string AssetId = BubblegumV2.AssetId(Key("merkleTree"), 7).Key;
        public readonly CompressedLeafService Service;
        public bool Burnt;
        public int ProofReads;
        private string _owner;

        public World()
        {
            _owner = Owner.PublicKey.Key;
            Rpc.OnSend = () => _owner = Buyer.Key;
            Service = new CompressedLeafService(Rpc, new DasClient(new HttpClient(this), "http://das.invalid"), Settings)
                { PollInterval = TimeSpan.Zero, RetryDelay = TimeSpan.Zero, ConfirmTimeout = TimeSpan.Zero };
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var method = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token)).RootElement.GetProperty("method").GetString();
            var hash = Key("collection").Key;
            object result;
            if (method == "getAssetProof")
            {
                ProofReads++;
                result = new { root = hash, proof = Proof, node_index = (1 << 18) + 7, tree_id = Key("merkleTree").Key };
            }
            else
                result = new
                {
                    id = AssetId, burnt = Burnt, content = new { json_uri = "u", metadata = new { name = "N", symbol = "S" } },
                    compression = new { compressed = true, tree = Key("merkleTree").Key, leaf_id = 7, data_hash = hash, creator_hash = hash },
                    ownership = new { owner = _owner }, grouping = new[] { new { group_key = "collection", group_value = hash } }
                };
            return new HttpResponseMessage { Content = new StringContent(JsonSerializer.Serialize(new { result })) };
        }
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
            Title = "N", Symbol = "S", JSONMetaDataURL = "https://example.invalid/n.json", Compressed = true, MintJournal = journal,
            SendToAddressAfterMinting = new Account().PublicKey.Key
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
            if (account.Key == Key("merkleTree").Key) return Task.FromResult(TreeAccount());
            var tree = Trees.Single(t => BubblegumV2.TreeConfigAddress(new PublicKey(t.Key)).Key == account.Key).Value;
            var data = new byte[96];
            BitConverter.GetBytes(tree.Capacity).CopyTo(data, 72);
            BitConverter.GetBytes(tree.Minted).CopyTo(data, 80);
            return Task.FromResult(data);
        }

        public readonly Queue<string> Rejections = new();
        public Action? OnSend;
        public Task<bool> AccountExistsAsync(PublicKey account) => Task.FromResult(false);
        public bool LoseReplies;
        public bool ExpireAtOnce;
        public ulong StatusSlot = 500;
        public Task<(string Blockhash, ulong LastValidBlockHeight)> GetLatestBlockhashAsync() =>
            Task.FromResult((NewBlockhashes ? new Account().PublicKey.Key : Blockhash, ExpireAtOnce ? Height - 1 : Height + 150));
        public bool NewBlockhashes;
        public Task<string> SendAsync(byte[] transaction)
        {
            Sent.Add(transaction);
            if (Rejections.TryDequeue(out var reason)) return Task.FromResult(reason);
            OnSend?.Invoke();
            return Task.FromResult<string>(null!);
        }
        public Task<(bool Found, bool Finalized, string Error, ulong Slot)> GetSignatureStatusAsync(string signature) =>
            LoseReplies ? throw new InvalidOperationException("Solana RPC could not read the transaction status: timed out")
            : Task.FromResult((Status != null, Status?.Finalized ?? false, (string)Status?.Error!, StatusSlot));
        public Task<(ulong Height, ulong Slot)> GetFinalizedBlockAsync() => Task.FromResult((Height, 500UL));
        public Task<IReadOnlyList<byte[]>> GetNoopInstructionDataAsync(string signature) => Task.FromResult<IReadOnlyList<byte[]>>(new[] { LeafEvent() });
    }
}

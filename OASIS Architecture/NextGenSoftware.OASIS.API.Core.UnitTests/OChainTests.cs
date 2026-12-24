using System.Text;
using FluentAssertions;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The published OCHAIN format and its pure checks. The storage and HyperDrive paths are in the integration tests.</summary>
public class OChainTests
{
    private static readonly Guid Author = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    private static Holon New(string name, Guid parent = default, int version = 1) => new()
    {
        Id = Guid.NewGuid(), Name = name, HolonType = HolonType.Holon, CreatedByAvatarId = Author, ParentHolonId = parent, Version = version,
        IsActive = true, MetaData = new Dictionary<string, object> { ["Active"] = "1", ["note"] = name }
    };

    private static Holon Stamped(Holon holon, IHolon? previous = null)
    {
        OChainStamp? stamp = null;
        if (previous != null) OChainStamp.TryRead(previous.MetaData, out stamp);
        OChainStamper.Stamp(holon, Author, stamp);
        return holon;
    }

    private static Holon NextOf(Holon before, string name)
    {
        var next = New(name, before.ParentHolonId, before.Version + 1);
        next.Id = before.Id;
        return Stamped(next, before);
    }

    private static OChainTree Tree(IHolon root, params IHolon[] loaded) => new(root, loaded, 100);

    // The expected values were computed by a separate Python program from the rules in OCHAIN_DESIGN.md. If this test fails,
    // the published format changed: every existing stamp would stop matching. Raise the format number instead.
    [Fact]
    public void FormatOneMatchesIndependentlyComputedVectors()
    {
        var holon = new Holon
        {
            Id = Guid.Parse("11111111-2222-3333-4444-555555555555"), Name = "Ada", HolonType = HolonType.Holon,
            MetaData = new Dictionary<string, object> { ["note"] = "caf\u00e9", ["born"] = new DateTime(1970, 1, 1, 0, 0, 1, DateTimeKind.Utc) }
        };
        var content = OChainCanonical.Content(holon);
        Convert.ToHexString(content).ToLowerInvariant().Should().Be(
            "00000009486f6c6f6e547970657300000005486f6c6f6e000000024964730000002431313131313131312d323232322d333333332d343434342d353535353535353535353535"
            + "0000000849735075626c69636200000000084d657461446174616f0000000200000004626f726e7400000000000003e8000000046e6f74657300000005636166c3a9000000044e616d657300000003416461");
        var salt = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray();
        var contentHash = OChainHash.ContentHash(salt, Author, content);
        OChainHash.Hex(contentHash).Should().Be("a2714b16b96c966c98700012a06e4362ec50029cc9e016d74ab9766d46bb8080");
        var commitment = OChainHash.Commitment(contentHash, OChainHash.NoCommitment, 1, 1700000000000);
        OChainHash.Hex(commitment).Should().Be("783509b06c3b4bc72c7307c114aebb89a727d7f2475893bddd37d4b46b220467");
        OChainHash.Hex(OChainHash.Node(commitment, OChainHash.NoChildren)).Should().Be("e7c7980c04466c9d4c18fee764d61ae23a59b3e085bf62e2c031c6069a007bec");
        var leaves = new[] { 1, 2, 3 }.Select(value => Enumerable.Repeat((byte)value, 32).ToArray()).ToArray();
        OChainHash.Hex(OChainHash.MerkleRoot(leaves)).Should().Be("2f24ed0e249c2edc0eb5c59228a875b3e3451f089b147d69f5dc5568b3ac6c9e");
    }

    [Fact]
    public void TheSameValuesHashTheSameInEveryStoredForm()
    {
        var time = new DateTime(2026, 12, 23, 10, 20, 30, 456, DateTimeKind.Utc);
        var id = Guid.NewGuid();
        byte[] Content(Dictionary<string, object> values) => OChainCanonical.Content(new Holon { Id = Author, HolonType = HolonType.Holon, MetaData = values });
        var original = Content(new() { ["i"] = 42, ["f"] = 0.1f, ["d"] = 1.50m, ["t"] = time.AddTicks(1234), ["g"] = id, ["n"] = null!,
            ["o"] = new Dictionary<string, object> { ["b"] = true, ["a"] = new object[] { 1, "x" } } });
        // As BSON and JSON stores hand them back: wider numbers, millisecond times, text ids, another key order, no null.
        var stored = Content(new() { ["o"] = new Dictionary<string, object> { ["a"] = new List<object> { 1L, "x" }, ["b"] = true }, ["g"] = id.ToString(),
            ["t"] = time, ["d"] = 1.5d, ["f"] = (double)0.1f, ["i"] = 42L });
        stored.Should().Equal(original);
        Content(new() { ["i"] = 43 }).Should().NotEqual(Content(new() { ["i"] = 42 }));
        Content(new() { ["i"] = "42" }).Should().NotEqual(Content(new() { ["i"] = 42 }));
    }

    [Fact]
    public void StampTextRoundTripsAndRefusesAnyOtherSpelling()
    {
        var holon = Stamped(New("a"));
        var text = (string)holon.MetaData[OChainStamp.MetadataKey];
        OChainStamp.TryParse(text, out var stamp).Should().BeTrue();
        stamp.ToString().Should().Be(text);
        stamp.Sequence.Should().Be(1);
        stamp.By.Should().Be(Author);
        stamp.StartsChain.Should().BeTrue();
        holon.MetaData[OChainStamp.WindowKey].Should().Be(stamp.Window);
        foreach (var bad in new[] { "", "2" + text[1..], text + ".x", text[..^1], text.Replace('.', ',') })
            OChainStamp.TryParse(bad, out _).Should().BeFalse(bad);
    }

    [Theory]
    [InlineData("name")]
    [InlineData("metadata")]
    [InlineData("added")]
    [InlineData("active")]
    [InlineData("parent")]
    [InlineData("author")]
    [InlineData("unreadable")]
    public void AnyChangeAfterTheStampIsAMismatch(string change)
    {
        var holon = Stamped(New("a"));
        OChainStamper.Check(holon).Should().Be(OChainCheck.Intact);
        switch (change)
        {
            case "name": holon.Name = "b"; break;
            case "metadata": holon.MetaData["note"] = "b"; break;
            case "added": holon.MetaData["extra"] = 1; break;
            case "active": holon.IsActive = false; break;
            case "parent": holon.ParentHolonId = Guid.NewGuid(); break;
            case "author":
                holon.MetaData[OChainStamp.MetadataKey] = ((string)holon.MetaData[OChainStamp.MetadataKey]).Replace(Author.ToString("N"), Guid.NewGuid().ToString("N"));
                break;
            default: holon.MetaData[OChainStamp.MetadataKey] = "nonsense"; break;
        }
        OChainStamper.Check(holon).Should().Be(OChainCheck.Mismatch);
    }

    [Fact]
    public void ADeletionIsStampedAndMarkingOrUnmarkingOneInTheDatabaseIsFound()
    {
        var holon = Stamped(New("a"));
        holon.IsActive = false; holon.DeletedDate = DateTime.UtcNow;
        OChainStamper.Check(holon).Should().Be(OChainCheck.Mismatch, "nothing stamped this deletion");
        holon.DeletedByAvatarId = Guid.NewGuid();
        OChainStamper.StampDeletion(holon);
        OChainStamper.Check(holon).Should().Be(OChainCheck.Intact);
        OChainStamp.TryRead(holon.MetaData, out var deletion).Should().BeTrue();
        deletion.Sequence.Should().Be(2);
        deletion.By.Should().Be(holon.DeletedByAvatarId);
        holon.DeletedDate = holon.DeletedDate.AddDays(1);
        OChainStamper.Check(holon).Should().Be(OChainCheck.Intact, "providers choose the date, so only the fact is covered");
        OChainStamper.StampDeletion(holon);
        OChainStamp.TryRead(holon.MetaData, out var again).Should().BeTrue();
        again.Sequence.Should().Be(2, "deleting it again changes nothing");
        holon.DeletedDate = DateTime.MinValue;
        OChainStamper.Check(holon).Should().Be(OChainCheck.Mismatch, "it was brought back in the database");
    }

    [Fact]
    public void ADeletionNeverSignsOffTamperingAndNeverStartsAHistory()
    {
        var tampered = Stamped(New("a"));
        tampered.Name = "changed in the database"; tampered.DeletedDate = DateTime.UtcNow;
        OChainStamper.StampDeletion(tampered);
        OChainStamper.Check(tampered).Should().Be(OChainCheck.Mismatch);
        var plain = New("b"); plain.DeletedDate = DateTime.UtcNow;
        OChainStamper.StampDeletion(plain);
        OChainStamper.Check(plain).Should().Be(OChainCheck.NoStamp);
    }

    [Fact]
    public void AStampThatAnEarlierVersionHadMakesTheHolonSuspect()
    {
        var one = Stamped(New("one")); var two = NextOf(one, "two");
        var removed = New("two", version: 3); removed.Id = one.Id;
        var lost = History(removed, one, two);
        lost.Status.Should().Be(OChainStatus.Suspect);
        lost.FirstMismatch.Version.Should().Be(3);

        var restarted = New("three", version: 4); restarted.Id = one.Id; Stamped(restarted);
        History(restarted, one, two).Status.Should().Be(OChainStatus.Suspect, "a new start hides the stamped versions before it");
        History(restarted, one, two, removed).FirstMismatch.Version.Should().Be(3);

        var before = New("before", version: 1); before.Id = one.Id; one.Version = 2; two.Version = 3;
        var adopted = History(two, before, one);
        adopted.Status.Should().Be(OChainStatus.Partial, "a version saved before OCHAIN was on is expected, but it is not checked");
        adopted.UnprotectedVersions.Should().Be(1);
        adopted.FirstMismatch.Should().BeNull();
        var plain = New("plain", version: 2); plain.Id = before.Id;
        History(plain, before).Status.Should().Be(OChainStatus.Unprotected);
    }

    [Fact]
    public void ReplicasAreComparedByTheirLinksNotByWhichIsNewer()
    {
        var one = Stamped(New("one")); var two = NextOf(one, "two"); var three = NextOf(two, "three"); var other = NextOf(one, "other"); var later = NextOf(other, "later");
        OChainReplicaState Compare(IHolon mine, IHolon theirs, IHolon[]? mineBefore = null, IHolon[]? theirsBefore = null)
            => OChainVerifier.Compare(mine, mineBefore, theirs, theirsBefore);
        Compare(two, two).Should().Be(OChainReplicaState.Same);
        Compare(two, one).Should().Be(OChainReplicaState.Behind);
        Compare(one, two).Should().Be(OChainReplicaState.Ahead);
        Compare(three, one, new[] { one, two }).Should().Be(OChainReplicaState.Behind);
        Compare(one, three, null, new[] { one, two }).Should().Be(OChainReplicaState.Ahead);
        Compare(two, other).Should().Be(OChainReplicaState.Conflict, "both match their stamps at the same sequence");
        Compare(two, later, new[] { one }, new[] { one, other }).Should().Be(OChainReplicaState.Conflict, "a later sequence that does not link back proves nothing");
        Compare(two, null!).Should().Be(OChainReplicaState.Missing);
        var bare = New("two"); bare.Id = two.Id;
        Compare(two, bare).Should().Be(OChainReplicaState.StampMissing);
        Compare(bare, two).Should().Be(OChainReplicaState.OnlyThisHasStamp);
        two.Name = "changed";
        Compare(one, two).Should().Be(OChainReplicaState.Broken);
    }

    [Fact]
    public void OnlyTheVersionABrokenCopyNamesOrItsSuccessorMayReplaceIt()
    {
        var one = Stamped(New("one")); var two = NextOf(one, "two"); var three = NextOf(two, "three"); var other = NextOf(one, "other");
        OChainStamp.TryRead(two.MetaData, out var claimed).Should().BeTrue();
        OChainVerifier.MayRepair(claimed, two).Should().BeTrue();
        OChainVerifier.MayRepair(claimed, three).Should().BeTrue();
        OChainVerifier.MayRepair(claimed, one).Should().BeFalse("it is older");
        OChainVerifier.MayRepair(claimed, other).Should().BeFalse("it is another version with the same sequence");
        OChainVerifier.MayRepair(null!, two).Should().BeFalse("an unreadable stamp names nothing");
        two.Name = "changed";
        OChainVerifier.MayRepair(claimed, two).Should().BeFalse();
    }

    [Fact]
    public void OneChangedChildIsFoundAndNamedWithItsPath()
    {
        var root = Stamped(New("root"));
        var branch = Stamped(New("branch", root.Id));
        var leaves = Enumerable.Range(0, 5).Select(index => Stamped(New("leaf " + index, branch.Id))).ToArray();
        var all = leaves.Append(branch).ToArray<IHolon>();
        var clean = OChainVerifier.VerifyTree(Tree(root, all));
        clean.Status.Should().Be(OChainStatus.Consistent);
        clean.CheckedHolons.Should().Be(7);

        leaves[3].Name = "changed in the database";
        var broken = OChainVerifier.VerifyTree(Tree(root, all));
        broken.Status.Should().Be(OChainStatus.Broken);
        broken.Root.Should().BeNull();
        broken.FirstMismatch.HolonId.Should().Be(leaves[3].Id);
        broken.FirstMismatch.Path.Should().Equal(root.Id, branch.Id, leaves[3].Id);
    }

    [Fact]
    public void TheRootIgnoresLoadOrderAndChangesWhenAChildIsRemovedOrResaved()
    {
        var root = Stamped(New("root"));
        var children = Enumerable.Range(0, 4).Select(index => Stamped(New("child " + index, root.Id))).ToArray<IHolon>();
        var hash = OChainHash.Hex(Tree(root, children).ComputeRoot());
        OChainHash.Hex(Tree(root, children.Reverse().ToArray()).ComputeRoot()).Should().Be(hash);
        OChainHash.Hex(Tree(root, children.Skip(1).ToArray()).ComputeRoot()).Should().NotBe(hash);
        OChainHash.Hex(Tree(root, children.Skip(1).Append(NextOf((Holon)children[0], "again")).ToArray()).ComputeRoot()).Should().NotBe(hash);
    }

    [Fact]
    public void TreesWithLoopsOrTooManyHolonsAreRefused()
    {
        var root = New("root"); var child = New("child", root.Id);
        root.ParentHolonId = child.Id;
        FluentActions.Invoking(() => Tree(root, child)).Should().Throw<OChainException>().Which.Code.Should().Be(OChainException.CycleCode);
        root.ParentHolonId = Guid.Empty;
        FluentActions.Invoking(() => new OChainTree(root, new[] { child }, 1)).Should().Throw<OChainException>().Which.Code.Should().Be(OChainException.TooLargeCode);
    }

    [Fact]
    public void UnstampedHolonsAreReportedAsPartialOrUnprotected()
    {
        var root = Stamped(New("root"));
        OChainVerifier.VerifyTree(Tree(root, New("plain", root.Id))).Status.Should().Be(OChainStatus.Partial);
        OChainVerifier.VerifyTree(Tree(New("plain"))).Status.Should().Be(OChainStatus.Unprotected);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(8)]
    public void EveryHolonInATreeCanBeProvedAndNoAlteredProofPasses(int siblings)
    {
        var root = Stamped(New("root"));
        var branch = Stamped(New("branch", root.Id));
        var leaves = Enumerable.Range(0, siblings).Select(index => Stamped(New("leaf " + index, branch.Id))).ToArray();
        var tree = Tree(root, leaves.Append(branch).ToArray<IHolon>());
        foreach (var holon in tree.Holons)
        {
            var proof = HolonManager.BuildOChainProof(holon, new[] { holon }, holon, tree, true);
            // It must survive the wire: a verifier gets JSON, not our objects.
            proof = JsonConvert.DeserializeObject<OChainProof>(JsonConvert.SerializeObject(proof))!;
            OChainProofs.Verify(proof).Should().BeTrue();
            proof.Root.Should().Be(OChainHash.Hex(tree.ComputeRoot()));
            foreach (var step in proof.Steps)
            {
                var hash = step.Hash;
                step.Hash = (hash[0] == '0' ? "1" : "0") + hash[1..];
                OChainProofs.Verify(proof).Should().BeFalse();
                step.Hash = hash;
            }
            proof.Content = Convert.ToBase64String(Encoding.UTF8.GetBytes("something else"));
            OChainProofs.Verify(proof).Should().BeFalse();
        }
    }

    [Fact]
    public void AnOldVersionIsProvedThroughTheVersionsAfterIt()
    {
        var one = Stamped(New("one")); var two = NextOf(one, "two"); var three = NextOf(two, "three");
        var proof = HolonManager.BuildOChainProof(one, new[] { two, three }, three, Tree(three), false);
        OChainProofs.Verify(proof).Should().BeTrue();
        proof.Sequence.Should().Be(1);
        proof.Content.Should().BeNull(); proof.Salt.Should().BeNull(); proof.By.Should().BeNull();
        proof.Steps.Count(step => step.Kind == nameof(OChainProofStepKind.Next)).Should().Be(2);
        FluentActions.Invoking(() => HolonManager.BuildOChainProof(one, new[] { three }, three, Tree(three), false))
            .Should().Throw<OChainException>().Which.Code.Should().Be(OChainException.HistoryCode);
    }

    private static OChainVerification History(IHolon current, params IHolon[] earlier)
    {
        var result = OChainVerifier.VerifyTree(Tree(current));
        OChainVerifier.VerifyHistory(result, current, earlier);
        return result;
    }

    [Fact]
    public void HistoryFindsChangedMissingAndRolledBackVersions()
    {
        var one = Stamped(New("one")); var two = NextOf(one, "two"); var three = NextOf(two, "three");
        var clean = History(three, one, two);
        clean.Status.Should().Be(OChainStatus.Consistent);
        clean.CheckedVersions.Should().Be(3);
        // Old versions may be pruned from the start, never from the middle.
        History(three, two).HistoryStartsAtSequence.Should().Be(2);
        History(three, two).Status.Should().Be(OChainStatus.Consistent);
        History(three, one).FirstMismatch.Sequence.Should().Be(3);
        two.Name = "rewritten";
        var broken = History(three, one, two);
        broken.Status.Should().Be(OChainStatus.Broken);
        broken.FirstMismatch.Version.Should().Be(2);
        two.Name = "two";
        // Sequence 2 put back as the newest record while sequence 3 is still in the archive.
        two.Version = 4;
        History(two, one, three).Status.Should().Be(OChainStatus.Broken);
    }

    [Fact]
    public void TwoSavesAtOnceAreAForkOrAreRelinkedAndNeverABreak()
    {
        var one = Stamped(New("one")); var left = NextOf(one, "left"); var right = NextOf(one, "right");
        right.Version = 3;
        var forked = History(right, one, left);
        forked.Status.Should().Be(OChainStatus.Consistent);
        forked.Forks.Should().Be(1);
        OChainStamper.Relink(right, left).Should().BeTrue();
        OChainStamp.TryRead(right.MetaData, out var stamp).Should().BeTrue();
        stamp.Sequence.Should().Be(3);
        History(right, one, left).Forks.Should().Be(0);
        OChainStamper.Relink(right, left).Should().BeFalse("a normal successor keeps its stamp on every provider");
    }

    [Fact]
    public void AWriteOverATamperedRecordNeverSignsTheTamperingOff()
    {
        var stored = Stamped(New("one"));
        var copy = New("one"); copy.Id = stored.Id; copy.MetaData = new Dictionary<string, object>(stored.MetaData);
        stored.Name = copy.Name = "changed in the database";
        OChainStamper.Relink(copy, stored).Should().BeFalse();
        OChainStamper.Check(copy).Should().Be(OChainCheck.Mismatch);
    }

    [Fact]
    public void ASelectedFieldSaveIsStampedAsTheMergedRecord()
    {
        var stored = Stamped(New("stored")); var submitted = NextOf(stored, "submitted"); var merged = NextOf(stored, "merged");
        merged.MetaData["kept"] = "from the stored record";
        OChainStamper.AfterMerge(merged, stored, submitted);
        OChainStamper.Check(merged).Should().Be(OChainCheck.Intact);
        History(merged, stored).Status.Should().Be(OChainStatus.Consistent);
    }

    [Fact]
    public void CoverageFollowsTheSettings()
    {
        var holon = New("a");
        OChainSettings On(Action<OChainSettings>? set = null) { var value = new OChainSettings { Enabled = true }; set?.Invoke(value); return value; }
        OChainStamper.Covers(null, holon, null).Should().BeFalse();
        OChainStamper.Covers(new OChainSettings { CoverAllHolons = true }, holon, null).Should().BeFalse("the master switch is off");
        OChainStamper.Covers(On(), holon, "app").Should().BeFalse();
        OChainStamper.Covers(On(value => value.CoverAllHolons = true), holon, null).Should().BeTrue();
        OChainStamper.Covers(On(value => value.CoveredAvatarIds.Add(Author.ToString())), holon, null).Should().BeTrue();
        OChainStamper.Covers(On(value => value.CoveredAppIds.Add("app")), holon, "app").Should().BeTrue();
        OChainStamper.Covers(On(value => value.CoveredHolonTypes.Add("holon")), holon, null).Should().BeTrue();
        holon.MetaData["oasis_revision_history"] = "current-only";
        OChainStamper.Covers(On(value => value.CoverAllHolons = true), holon, null).Should().BeFalse();
    }

    private static byte[][] Values(int count) => Enumerable.Range(1, count).Select(value => OChainHash.Sha256(BitConverter.GetBytes(value))).ToArray();

    private static OChainAnchor Anchor(params byte[][] values)
        => OChainAnchor.Create(OChainAnchor.IdFor("2026122310", 0), "2026122310", 0, 1, values, new[] { "SolanaOASIS" }, DateTime.UtcNow);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(64)]
    public void EveryValueInABatchReachesItsRootAndNoOtherDoes(int count)
    {
        var values = Values(count);
        var anchor = Anchor(values.Reverse().Concat(values).ToArray());
        anchor.LeafCount.Should().Be(count, "a repeated value is stored once");
        anchor.Root.Should().Be(Anchor(values).Root, "the order values arrive in does not matter");
        anchor.Text.Should().Be("oasis-ochain:1:" + anchor.Root).And.HaveLength(79);
        anchor.IsIntact().Should().BeTrue();
        foreach (var value in values)
        {
            OChainProofs.TryApply(value, anchor.Prove(value), out var root).Should().BeTrue();
            OChainHash.Hex(root).Should().Be(anchor.Root);
        }
        anchor.Prove(OChainHash.Sha256(new byte[] { 9 })).Should().BeNull();
    }

    [Fact]
    public void AChangedAnchorRecordIsFoundAndItsSummaryHasNoLeaves()
    {
        var anchor = Anchor(Values(3));
        var other = Anchor(Values(4));
        var stored = JsonConvert.DeserializeObject<OChainAnchor>(JsonConvert.SerializeObject(anchor))!;
        stored.IsIntact().Should().BeTrue();
        stored.Leaves = other.Leaves;
        stored.IsIntact().Should().BeFalse("the count is wrong");
        stored.LeafCount = other.LeafCount;
        stored.IsIntact().Should().BeFalse("the root is wrong");
        anchor.Summary().Leaves.Should().BeNull();
        anchor.Leaves.Should().NotBeNull();
        OChainAnchor.IdFor("2026122310", 0).Should().Be(anchor.Id).And.NotBe(OChainAnchor.IdFor("2026122310", 1)).And.NotBe(OChainAnchor.IdFor("2026122311", 0));
    }

    [Fact]
    public void OnlyKnownTestNetworksAreWrittenToUnlessMainNetworksAreAllowed()
    {
        var local = new Uri("http://127.0.0.1:8899");
        var remote = new Uri("https://api.example.org");
        foreach (var network in new[]
        {
            OChainNetwork.Evm(1337), OChainNetwork.Evm(11155111), OChainNetwork.Solana("EtWTRABZaYq6iMfeYKouRu166VU2xqa1wcaWoxPkrZBG", remote),
            OChainNetwork.Solana("SomeLocalGenesis", local)
        })
            network.Invoking(item => item.Require(false)).Should().NotThrow();
        foreach (var network in new[]
        {
            OChainNetwork.Evm(1), OChainNetwork.Evm(137), OChainNetwork.Evm(8453), OChainNetwork.Evm(123456789), OChainNetwork.Evm(0),
            OChainNetwork.Solana("5eykt4UsFv8P8NJdTREpY1vzqKqZKvdpKuc147dw2N9d", local), OChainNetwork.Solana("SomeLocalGenesis", remote)
        })
        {
            network.Invoking(item => item.Require(false)).Should().Throw<OChainException>().Which.Code.Should().Be(OChainException.MainnetCode);
            network.Invoking(item => item.Require(true)).Should().NotThrow();
        }
    }

    [Fact]
    public void AnchoringIsOffByDefaultAndItsRecordsAreNeverStampedOrSavedByAnybodyElse()
    {
        var settings = new OChainSettings { Enabled = true, CoverAllHolons = true };
        settings.Anchoring.Enabled.Should().BeFalse();
        settings.Anchoring.AllowMainnet.Should().BeFalse();
        var record = New("planted");
        record.MetaData["oasis_ochain_record"] = "anchor";
        OChainStamper.Covers(settings, record, null).Should().BeFalse();
        SystemHolonWrites.IsOwnedRecord(record).Should().BeTrue();
    }
}

using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The rules for missing anchors, remembered commitments, gaps and repairs, with any clock and any chain answer.</summary>
public class OChainReviewTests
{
    private static readonly Guid Author = Guid.NewGuid();
    private static readonly DateTime Ten = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Due = TimeSpan.FromMinutes(65);

    private static OChainStamp StampAt(long sequence, DateTime at) => new(sequence, new DateTimeOffset(at).ToUnixTimeMilliseconds(), Author,
        OChainHash.Sha256(BitConverter.GetBytes(sequence)), new byte[32], OChainHash.Sha256(BitConverter.GetBytes(sequence + 1000)));

    private static OChainAnchor AnchorOf(string window, DateTime createdAt, params byte[][] values)
        => OChainAnchor.Create(OChainAnchor.IdFor(window, 0), window, 0, 1, values, new[] { "SolanaOASIS" }, createdAt);

    private static readonly byte[] Other = OChainHash.Sha256(new byte[] { 7 });

    private static async Task<OChainVerification> CheckAsync(DateTime now, OChainChainAnswer answer, IEnumerable<OChainAnchor> anchors, params OChainStamp[] stamps)
    {
        var result = new OChainVerification { Status = OChainStatus.Consistent, Message = "All 1 holons match." };
        var check = new OChainAnchorCheck(result, Guid.NewGuid(), window => Task.FromResult(anchors.Where(item => item.Window == window).ToList()),
            _ => Task.FromResult(answer), Due, 48, now);
        await check.RunAsync(stamps.Select(stamp => ((int)stamp.Sequence, stamp)).ToList());
        return result;
    }

    [Fact]
    public async Task AnAnchoredVersionIsCountedAndStaysVerified()
    {
        var stamp = StampAt(1, Ten.AddMinutes(5));
        var result = await CheckAsync(Ten.AddHours(5), OChainChainAnswer.Confirmed, new[] { AnchorOf("2026122310", Ten.AddHours(1.2), stamp.Commitment) }, stamp);
        (result.Status, result.AnchoredVersions, result.NotAnchoredVersions).Should().Be((OChainStatus.Consistent, 1, 0));
    }

    [Fact]
    public async Task ARemovedAnchorRecordIsSuspectWhenALaterHourWasAnchored()
    {
        var result = await CheckAsync(Ten.AddHours(9), OChainChainAnswer.Confirmed, new[] { AnchorOf("2026122315", Ten.AddHours(6.2), Other) }, StampAt(1, Ten.AddMinutes(5)));
        (result.Status, result.NotAnchoredVersions).Should().Be((OChainStatus.Suspect, 1));
        result.Message.Should().Contain("2026122310").And.Contain("missing");
    }

    [Fact]
    public async Task AnHourThatIsNotDueOrWasNeverAnchoredIsPartial()
    {
        var early = await CheckAsync(Ten.AddMinutes(70), OChainChainAnswer.Confirmed, Array.Empty<OChainAnchor>(), StampAt(1, Ten.AddMinutes(5)));
        early.Status.Should().Be(OChainStatus.Partial);
        early.Message.Should().Contain("not anchored yet");
        var off = await CheckAsync(Ten.AddDays(9), OChainChainAnswer.Confirmed, Array.Empty<OChainAnchor>(), StampAt(1, Ten.AddMinutes(5)));
        off.Status.Should().Be(OChainStatus.Partial);
        off.Message.Should().Contain("may have been off");
    }

    [Theory]
    [InlineData((int)OChainChainAnswer.Denied, OChainStatus.Suspect)]
    [InlineData((int)OChainChainAnswer.Waiting, OChainStatus.Partial)]
    [InlineData((int)OChainChainAnswer.Unreachable, OChainStatus.Partial)]
    public async Task AnAnchorThatNoChainConfirmsIsNeverVerified(int answer, OChainStatus expected)
    {
        var stamp = StampAt(1, Ten.AddMinutes(5));
        var result = await CheckAsync(Ten.AddHours(5), (OChainChainAnswer)answer, new[] { AnchorOf("2026122310", Ten.AddHours(1.2), stamp.Commitment) }, stamp);
        (result.Status, result.AnchoredVersions, result.NotAnchoredVersions).Should().Be((expected, 0, 1));
    }

    [Fact]
    public async Task AVersionThatWasSavedAgainBeforeItsHourWasAnchoredIsNotCounted()
    {
        var (first, second) = (StampAt(1, Ten.AddMinutes(58)), StampAt(2, Ten.AddMinutes(62)));
        var anchors = new[] { AnchorOf("2026122310", Ten.AddMinutes(66), Other), AnchorOf("2026122311", Ten.AddMinutes(126), second.Commitment) };
        foreach (var stored in new[] { anchors, anchors.Skip(1).ToArray() }) // With other holons in that hour, and without any.
        {
            var result = await CheckAsync(Ten.AddHours(9), OChainChainAnswer.Confirmed, stored, first, second);
            (result.Status, result.AnchoredVersions, result.NotAnchoredVersions).Should().Be((OChainStatus.Consistent, 1, 0));
        }
    }

    [Fact]
    public async Task AStampMadeAgainOrAChangedAnchorRecordIsSuspect()
    {
        var forged = await CheckAsync(Ten.AddHours(9), OChainChainAnswer.Confirmed, new[] { AnchorOf("2026122310", Ten.AddHours(1.2), Other) }, StampAt(1, Ten.AddMinutes(5)));
        forged.Status.Should().Be(OChainStatus.Suspect);
        forged.Message.Should().Contain("covered again at the holon's next save");
        var stamp = StampAt(1, Ten.AddMinutes(5));
        var record = AnchorOf("2026122310", Ten.AddHours(1.2), stamp.Commitment);
        record.Root = OChainHash.Hex(Other);
        (await CheckAsync(Ten.AddHours(9), OChainChainAnswer.Confirmed, new[] { record }, stamp)).Status.Should().Be(OChainStatus.Suspect);
    }

    private static Holon Version(int version, Holon? before = null)
    {
        var holon = new Holon { Id = before?.Id ?? Guid.NewGuid(), Name = "version " + version, Version = version, CreatedByAvatarId = Author, IsActive = true, MetaData = new Dictionary<string, object>() };
        OChainStamp? stamp = null;
        if (before != null) OChainStamp.TryRead(before.MetaData, out stamp);
        OChainStamper.Stamp(holon, Author, stamp);
        return holon;
    }

    private static List<Holon> Versions(int count)
    {
        var all = new List<Holon> { Version(1) };
        while (all.Count < count) all.Add(Version(all.Count + 1, all[^1]));
        return all;
    }

    private static byte[] CommitmentOf(IHolon holon) { OChainStamp.TryRead(holon.MetaData, out var stamp); return stamp.Commitment; }

    private static OChainVerification Known(IHolon current, IEnumerable<IHolon> earlier, byte[] known)
    {
        var result = OChainVerifier.VerifyTree(new OChainTree(current, null, 1));
        OChainVerifier.VerifyKnown(result, current, earlier, known);
        return result;
    }

    [Fact]
    public void ARememberedCommitmentShowsARollbackAndARewrite()
    {
        var all = Versions(4);
        foreach (var seen in all) Known(all[3], all.Take(3), CommitmentOf(seen)).Status.Should().Be(OChainStatus.Consistent);
        var rolledBack = Known(all[1], all.Take(1), CommitmentOf(all[3]));
        rolledBack.Status.Should().Be(OChainStatus.Broken);
        rolledBack.Root.Should().BeNull();
        var rewritten = Versions(4);
        Known(rewritten[3], rewritten.Take(3), CommitmentOf(all[3])).Status.Should().Be(OChainStatus.Broken);
    }

    [Fact]
    public void ARememberedCommitmentIsNotCalledBrokenWhenThatCannotBeKnown()
    {
        var all = Versions(4);
        Known(all[3], Array.Empty<IHolon>(), CommitmentOf(all[0])).Status.Should().Be(OChainStatus.Partial, "the versions in between are not stored here");
        var fork = Version(3, all[1]);
        Known(fork, all.Take(3), CommitmentOf(all[2])).Status.Should().Be(OChainStatus.Suspect, "that version is still stored");
    }

    [Fact]
    public void AGapIsSuspectButAVersionThatDoesNotFollowItsNeighbourIsBroken()
    {
        OChainVerification History(IHolon current, params IHolon[] earlier)
        {
            var result = OChainVerifier.VerifyTree(new OChainTree(current, null, 1));
            OChainVerifier.VerifyHistory(result, current, earlier);
            return result;
        }
        var all = Versions(5);
        var gap = History(all[4], all[0], all[3]);
        gap.Status.Should().Be(OChainStatus.Suspect);
        gap.Message.Should().Contain("Versions 2 to 3").And.Contain("includeReplicas");
        var replaced = Version(4, Version(3, Version(2, all[0])));
        History(all[4], all[0], all[1], all[2], replaced).Status.Should().Be(OChainStatus.Broken);
        all[0].Name = "changed";
        History(all[4], all[0], all[3]).Status.Should().Be(OChainStatus.Broken, "a changed version says more than a gap");
    }

    [Fact]
    public void ARepairOnlyReplacesTheRecordThatWasReadAsBroken()
    {
        var broken = Version(2, Version(1));
        broken.Name = "changed outside OASIS";
        using (OChainRepair.Enter(broken))
        {
            broken.Invoking(item => OChainRepair.Require(item.Id, () => item)).Should().NotThrow();
            var saved = Version(3, broken);
            saved.Invoking(item => OChainRepair.Require(item.Id, () => item)).Should().Throw<OChainException>().Which.Code.Should().Be(OChainException.ReplicaCode);
            broken.Invoking(item => OChainRepair.Require(item.Id, () => null!)).Should().Throw<OChainException>();
            broken.Invoking(_ => OChainRepair.Require(Guid.NewGuid(), () => null!)).Should().NotThrow("another holon is not being repaired");
        }
        broken.Invoking(item => OChainRepair.Require(item.Id, () => null!)).Should().NotThrow("ordinary saves are not checked");
    }

    [Fact]
    public void AnchorSpendingIsLimitedByDefaultAndOnDemandAnchorsCanBeFoundByDay()
    {
        var settings = new OChainSettings().Anchoring;
        settings.MaxAttemptsPerAnchor.Should().Be(5);
        settings.MaxTransactionsPerDay.Should().Be(48);
        OChainAnchor.IdForDemand(Ten, 0).Should().Be(OChainAnchor.IdForDemand(Ten.AddHours(13), 0)).And.NotBe(OChainAnchor.IdForDemand(Ten, 1))
            .And.NotBe(OChainAnchor.IdForDemand(Ten.AddDays(1), 0)).And.NotBe(OChainAnchor.IdFor("20261223", 0));
        (settings.AllowMainnet, settings.MainnetMaxFeePerTransaction, settings.MainnetMaxFeePerDay).Should().Be((false, 0m, 0m));
        OChainNetwork.Evm(1337).MinimumConfirmations.Should().Be(2);
        OChainNetwork.Evm(1).MinimumConfirmations.Should().Be(0);
    }

    [Fact]
    public void AnOrdinarySaveCannotUseTheIdOfAnAnchor()
    {
        foreach (var id in Enumerable.Range(0, 500).SelectMany(number => new[] { OChainAnchor.IdFor(OChainAnchor.WindowOf(Ten.AddHours(number)), 0), OChainAnchor.IdForDemand(Ten, number) }))
        {
            OChainAnchor.IsReservedId(id).Should().BeTrue();
            var holon = new Holon { Id = id, Name = "in the way" };
            holon.Invoking(item => SystemHolonWrites.Demand(item)).Should().Throw<SystemHolonWriteDeniedException>();
            using (SystemHolonWrites.Enter()) holon.Invoking(item => SystemHolonWrites.Demand(item)).Should().NotThrow();
        }
        Enumerable.Range(0, 1000).Select(_ => Guid.NewGuid()).Should().NotContain(id => OChainAnchor.IsReservedId(id));
        new Holon { Id = Guid.NewGuid() }.Invoking(item => SystemHolonWrites.Demand(item)).Should().NotThrow();
        OChainAnchor.IsReservedId(Guid.Empty).Should().BeFalse();
    }

    [Fact]
    public void AnHourlyAnchorIsSentOnlyWhileTheDailyLimitsCanCountItsHour()
    {
        var value = OChainHash.Sha256(new byte[] { 1 });
        // Made late, 40 hours after its hour: it is judged by the hour and not by when it was made.
        var hourly = AnchorOf("2026122310", Ten.AddHours(40), value);
        hourly.MayBeSentAt(Ten.AddHours(48), 48).Should().BeTrue();
        hourly.MayBeSentAt(Ten.AddHours(49.1), 48).Should().BeFalse();
        var demand = OChainAnchor.Create(OChainAnchor.IdForDemand(Ten, 0), null, 0, 1, new[] { value }, new[] { "SolanaOASIS" }, Ten);
        demand.MayBeSentAt(Ten.AddHours(48), 48).Should().BeTrue();
        demand.MayBeSentAt(Ten.AddHours(48.1), 48).Should().BeFalse();
    }

    [Fact]
    public void ATransactionIsTakenAsDroppedOnlyTenMinutesAfterTheLastSend()
    {
        var chain = new OChainAnchorChain { Sends = { new OChainAnchorSend { At = Ten.AddHours(-1) }, new OChainAnchorSend { At = Ten } } };
        chain.IsDropped(Ten.AddMinutes(9)).Should().BeFalse();
        chain.IsDropped(Ten.AddMinutes(10)).Should().BeTrue();
    }

    [Theory]
    [InlineData(1, 0, 0, 0, null)]          // the defaults allow nothing
    [InlineData(1, 0.01, 0, 0, null)]       // both limits are needed
    [InlineData(1, 0, 0.05, 0, null)]
    [InlineData(1, 0.01, 0.05, 0, 0.01)]
    [InlineData(1, 0.01, 0.05, 0.045, 0.005)] // what is left of the day
    [InlineData(1, 0.01, 0.05, 0.05, null)]
    [InlineData(8453, 0.01, 0.05, 0, null)] // Base adds a fee that is not known before sending
    public void AMainNetworkSpendsNothingUnlessBothFeeLimitsAllowIt(long chain, double perTransaction, double perDay, double spent, double? expected)
    {
        var ask = () => OChainNetwork.Evm(chain).FeeAllowance((decimal)perTransaction, (decimal)perDay, (decimal)spent);
        if (expected == null) ask.Should().Throw<OChainException>();
        else ask().Should().Be((decimal)expected.Value);
    }
}

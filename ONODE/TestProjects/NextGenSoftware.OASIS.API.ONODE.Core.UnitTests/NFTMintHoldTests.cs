using NextGenSoftware.OASIS.API.Core.Holons;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

public class NFTMintHoldTests
{
    // Records what the hold asks for. The stored counter itself is tested in Core.
    internal sealed class RecordingAllowance : IMintAllowance
    {
        public readonly List<(MintMeter Meter, int Minted, int Released)> Settled = new();
        public int LimitFor = int.MaxValue;
        public bool Finished;

        public Task<OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count, string idempotencyKey, string requestFingerprint, bool retrySafe = false)
            => Task.FromResult(count > LimitFor
                ? new OASISResult<MintReserveOutcome> { IsError = true, ErrorCode = MintAllowanceMonth.LimitReachedCode, Message = "limit" }
                : new OASISResult<MintReserveOutcome>(new MintReserveOutcome(Finished ? null : new MintReservation(avatarId, meter, "2026-12", "key", count), Finished ? "minted" : null)));

        public Task<OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed, string completedResult)
        {
            Settled.Add((reservation.Meter, minted, provenFailed));
            return Task.FromResult(new OASISResult<bool>(true));
        }

        public Task<OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter) => throw new NotSupportedException();
    }

    private static Task<OASISResult<NFTManager.MintHold>> Open(RecordingAllowance allowance, bool retrySafe, params (MintMeter, int)[] planned)
        => NFTManager.MintHold.OpenAsync(allowance, Guid.NewGuid(), planned, "key", "print", retrySafe);

    [Fact]
    public async Task WhatWasNotMintedIsGivenBackOnceAndUnknownOutcomesAreKept()
    {
        var allowance = new RecordingAllowance();
        var hold = (await Open(allowance, false, (MintMeter.Normal, 5))).Result;
        hold.Minted(false);
        hold.Minted(false);
        hold.OutcomeUnknown(false);
        await hold.SettleAsync();
        await hold.SettleAsync();
        allowance.Settled.Should().Equal((MintMeter.Normal, 2, 2));
    }

    [Fact]
    public void AMintAttemptIsReadOnlyFromTheJournalsOwnRecord()
    {
        var planted = new Holon { Id = Guid.NewGuid() };
        planted.MetaData = new Dictionary<string, object> { ["nftMintAttempt"] = "{\"Signature\":\"s\"}" };
        NFTManager.HolonNftMintJournal.Read(planted).IsError.Should().BeTrue();

        planted.MetaData["oasisEntityType"] = "nftMintAttempt";
        NFTManager.HolonNftMintJournal.Read(planted).Result.Signature.Should().Be("s");
        NFTManager.HolonNftMintJournal.Read(null).IsError.Should().BeFalse();
    }

    [Fact]
    public async Task ARefusedSecondMeterReleasesTheFirst()
    {
        var allowance = new RecordingAllowance { LimitFor = 3 };
        var hold = await Open(allowance, false, (MintMeter.Compressed, 2), (MintMeter.Normal, 4));
        hold.ErrorCode.Should().Be(MintAllowanceMonth.LimitReachedCode);
        allowance.Settled.Should().Equal((MintMeter.Compressed, 0, 2));
    }

    [Fact]
    public async Task AFinishedRequestRunsAgainOnlyWhenItIsJournaled()
    {
        var allowance = new RecordingAllowance { Finished = true };
        (await Open(allowance, false, (MintMeter.Normal, 1))).ErrorCode.Should().Be(NFTManager.MintAlreadyCompletedErrorCode);
        (await Open(allowance, true, (MintMeter.Normal, 1))).IsError.Should().BeFalse();
        allowance.Settled.Should().BeEmpty();
    }

    [Fact]
    public void EachMeterIsPlannedSeparately()
        => NFTManager.PlanByMeter(new[] { (true, 2), (false, 1), (true, 3) })
            .OrderBy(item => item.Meter).Should().Equal((MintMeter.Normal, 1), (MintMeter.Compressed, 5));
}

// Changes the host's allowance, so it runs alone.
[CollectionDefinition("Mint allowance off", DisableParallelization = true)]
public sealed class MintAllowanceOffCollection { }

[Collection("Mint allowance off")]
public class NFTMintUncountedHostTests
{
    [Fact]
    public async Task AHostThatCountsNothingRefusesAPlanMint()
    {
        using var world = new NFTTestWorld();
        var caller = Guid.NewGuid();
        world.SignIn(caller);
        var counted = NFTManager.MintAllowance;
        NFTManager.MintAllowance = null;
        try
        {
            var minted = await world.NFTs(caller).CountDirectMintAsync<string>(() => throw new InvalidOperationException("must not mint"));

            minted.ErrorCode.Should().Be(NFTManager.MintPlanUnavailableErrorCode);
            minted.Message.Should().Be(NFTManager.MintNotCountedHereMessage);
        }
        finally { NFTManager.MintAllowance = counted; }
    }

    [Theory]
    [InlineData(NftMintErrorCodes.NothingSent, 1)]
    [InlineData(null, 0)]
    public async Task AFailedDirectMintGivesItsSlotBackOnlyWhenNothingWasSent(string? code, int released)
    {
        using var world = new NFTTestWorld();
        var caller = Guid.NewGuid();
        world.SignIn(caller);
        var allowance = new NFTMintHoldTests.RecordingAllowance();
        var counted = NFTManager.MintAllowance;
        NFTManager.MintAllowance = allowance;
        try
        {
            var failed = await world.NFTs(caller).CountDirectMintAsync(() => Task.FromResult(
                new OASISResult<string> { IsError = true, ErrorCode = code, Message = "no." }));

            allowance.Settled.Should().Equal((MintMeter.Normal, 0, released));
            failed.Message.Should().Be(released == 1 ? "no." : "no. " + NFTManager.MintOutcomeUnknownMessage);
        }
        finally { NFTManager.MintAllowance = counted; }
    }
}

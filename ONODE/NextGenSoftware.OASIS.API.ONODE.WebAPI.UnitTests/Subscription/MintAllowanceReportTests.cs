using System;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

// Inside the namespace, or the WebAPI's own Avatar class wins.
using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>What a caller is told about its allowance, and what happens on a server with nowhere to count.</summary>
[Collection("Api key gate DNA")]
public sealed class MintAllowanceReportTests : IDisposable
{
    private readonly IMintAllowance? saved = NFTManager.MintAllowance;

    public void Dispose() => NFTManager.MintAllowance = saved!;

    private static Avatar Caller(AvatarType type) => new() { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(type) };

    [Fact]
    public async Task AWizardIsUnlimitedAndNobodyElseIsAnonymous()
    {
        (await MintAllowanceReport.ForAsync(Caller(AvatarType.Wizard))).Result.Unlimited.Should().BeTrue();
        (await MintAllowanceReport.ForAsync(null!)).IsError.Should().BeTrue();
    }

    [Fact]
    public async Task AnAllowanceThatStartUpCannotMakeYetIsUsedOnceItCan()
    {
        IMintAllowance? ready = null;
        var deferred = new MintLimitsRegistration.DeferredMintAllowance(() => Task.FromResult(ready!));
        (await deferred.ReserveAsync(Guid.NewGuid(), MintMeter.Normal, 1, null!, "f")).ErrorCode
            .Should().Be(NFTManager.MintPlanUnavailableErrorCode);

        // The system account id arrives when OASIS boots; a server with nowhere to count stands in for the real allowance.
        ready = new CountingAllowance();
        (await deferred.ReserveAsync(Guid.NewGuid(), MintMeter.Normal, 1, null!, "f")).IsError.Should().BeFalse();
    }

    private sealed class CountingAllowance : IMintAllowance
    {
        public Task<NextGenSoftware.OASIS.Common.OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count,
            string idempotencyKey, string requestFingerprint, bool retrySafe = false)
            => Task.FromResult(new NextGenSoftware.OASIS.Common.OASISResult<MintReserveOutcome>());

        public Task<NextGenSoftware.OASIS.Common.OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed,
            string completedResult) => Task.FromResult(new NextGenSoftware.OASIS.Common.OASISResult<bool>(true));

        public Task<NextGenSoftware.OASIS.Common.OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter)
            => Task.FromResult(new NextGenSoftware.OASIS.Common.OASISResult<MintAllowanceView>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-guid")]
    public async Task WithNoSystemAccountAPaidPlanCannotMint(string account)
    {
        var dna = new NextGenSoftware.OASIS.API.DNA.OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { OASISSystemAccountId = account, SubscriptionConfig = new() }
        };
        dna.OASIS.SubscriptionConfig.MintLimits = new();

        MintLimitsRegistration.Apply(null!, () => dna);

        var reserved = await NFTManager.MintAllowance!.ReserveAsync(Guid.NewGuid(), MintMeter.Normal, 1, null, "f");
        reserved.IsError.Should().BeTrue();
        reserved.ErrorCode.Should().Be(NFTManager.MintPlanUnavailableErrorCode);
        (await MintAllowanceReport.ForAsync(Caller(AvatarType.User))).IsError.Should().BeTrue();
    }
}

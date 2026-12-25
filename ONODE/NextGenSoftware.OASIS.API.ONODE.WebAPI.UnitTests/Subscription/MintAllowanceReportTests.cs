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

        MintLimitsRegistration.Apply(null!, dna);

        var reserved = await NFTManager.MintAllowance!.ReserveAsync(Guid.NewGuid(), MintMeter.Normal, 1, null, "f");
        reserved.IsError.Should().BeTrue();
        reserved.ErrorCode.Should().Be(NFTManager.MintPlanUnavailableErrorCode);
        (await MintAllowanceReport.ForAsync(Caller(AvatarType.User))).IsError.Should().BeTrue();
    }
}

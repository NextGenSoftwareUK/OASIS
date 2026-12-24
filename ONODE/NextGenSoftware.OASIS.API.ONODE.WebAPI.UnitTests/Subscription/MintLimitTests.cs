using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

public sealed class MintLimitTests
{
    private static MintLimitsConfig Limits(bool founders = true)
    {
        var limits = new MintLimitsConfig();
        limits.Founders.Enabled = founders;
        return limits;
    }

    [Theory]
    [InlineData(null, FounderTier.Genesis, 0, 2000)]
    [InlineData("gold", null, 22, 1000)]
    [InlineData("gold", FounderTier.Genesis, 22, 2000)]
    [InlineData("bronze", FounderTier.Genesis, 2, 2000)]
    [InlineData("silver", FounderTier.CoreBuilder, 7, 500)]
    [InlineData(null, FounderTier.EarlySupporter, 0, 50)]
    [InlineData(null, null, 0, 0)]
    public void PlanAndFounderGrantGiveTheMonthsLimits(string plan, FounderTier? tier, int normal, int compressed)
    {
        Assert.Equal(normal, SubscriptionMintAllowance.Limit(Limits(), plan, tier, MintMeter.Normal));
        Assert.Equal(compressed, SubscriptionMintAllowance.Limit(Limits(), plan, tier, MintMeter.Compressed));
    }

    [Fact]
    public void FounderGrantsAreOffUntilSwitchedOn()
    {
        Assert.False(new MintLimitsConfig().Founders.Enabled);
        Assert.Equal(0, SubscriptionMintAllowance.Limit(Limits(false), null, FounderTier.Genesis, MintMeter.Compressed));
    }
}

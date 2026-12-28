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
    [InlineData(null, FounderTier.Genesis, 0, 750)]
    [InlineData("gold", null, 22, 1000)]
    [InlineData("gold", FounderTier.Genesis, 22, 1000)]
    [InlineData("bronze", FounderTier.Genesis, 2, 750)]
    [InlineData("silver", FounderTier.CoreBuilder, 7, 500)]
    [InlineData(null, FounderTier.EarlySupporter, 0, 50)]
    [InlineData(null, null, 0, 0)]
    public void PlanAndFounderGrantGiveTheMonthsLimits(string plan, FounderTier? tier, int normal, int compressed)
    {
        Assert.Equal(normal, SubscriptionMintAllowance.Limit(Limits(), plan, tier, MintMeter.Normal));
        Assert.Equal(compressed, SubscriptionMintAllowance.Limit(Limits(), plan, tier, MintMeter.Compressed));
    }

    [Theory]
    [InlineData(30_000, 3_000_000)]
    [InlineData(300_000, 3_000_000)]
    [InlineData(30_000_000, 30_000_000)]
    public void GenesisGetsTheHigherRequestLimitAndIsRefusedPastIt(int planLimit, int expected)
    {
        var limit = SubscriptionMintAllowance.RequestLimit(Limits(), planLimit, FounderTier.Genesis);
        Assert.Equal(expected, limit);
        var policy = new SubscriptionUsagePolicy { MonthlyRequestLimit = limit };
        SubscriptionUsagePolicyEvaluator.EnsureAuthorized(policy, new SubscriptionUsageAggregate { MonthlyRequests = limit - 1 }, 0, 0);
        var refused = Assert.Throws<SubscriptionUsageLimitException>(() =>
            SubscriptionUsagePolicyEvaluator.EnsureAuthorized(policy, new SubscriptionUsageAggregate { MonthlyRequests = limit }, 0, 0));
        Assert.Equal("MONTHLY_REQUEST_LIMIT_EXCEEDED", refused.Code);
    }

    [Fact]
    public async System.Threading.Tasks.Task CatalogueShowsEachPlansMintNumbers()
    {
        var plans = await new SubscriptionPlanCatalogue(new Prices(), () => new MintLimitsConfig()).GetAllAsync();
        var gold = System.Linq.Enumerable.Single(plans, plan => plan.Id == "gold");
        Assert.Equal(22, gold.MonthlyNormalMints);
        Assert.Contains("1,000 compressed and 22 normal NFTs a month", gold.Features);
        Assert.DoesNotContain(System.Linq.Enumerable.Single(plans, plan => plan.Id == "free").Features, line => line.Contains("NFTs a month"));
        Assert.Contains("NFT minting limits by contract", System.Linq.Enumerable.Single(plans, plan => plan.Id == "enterprise").Features);
        Assert.Equal("GBP", gold.Currency);
        Assert.Equal(100, System.Linq.Enumerable.Single(plans, plan => plan.Id == "free").MaxStorageMB);
    }

    private sealed class Prices : ISubscriptionPlanPriceReader
    {
        public System.Threading.Tasks.Task<SubscriptionPlanPrice> GetAsync(string planId, System.Threading.CancellationToken token)
            => System.Threading.Tasks.Task.FromResult(new SubscriptionPlanPrice(99, "GBP", "month"));
    }

    [Fact]
    public void FounderGrantsAreOffUntilSwitchedOn()
    {
        Assert.False(new MintLimitsConfig().Founders.Enabled);
        Assert.Equal(0, SubscriptionMintAllowance.Limit(Limits(false), null, FounderTier.Genesis, MintMeter.Compressed));
    }
}

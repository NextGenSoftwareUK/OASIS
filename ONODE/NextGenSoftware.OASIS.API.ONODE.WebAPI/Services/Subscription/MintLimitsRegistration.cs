using System;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>Turns the monthly mint limits on for this API when the DNA says so.</summary>
public static class MintLimitsRegistration
{
    public static void Apply(IServiceProvider services, OASISDNA dna)
    {
        MintLimitsConfig limits = dna?.OASIS?.SubscriptionConfig?.MintLimits;
        if (limits?.Enabled != true)
        {
            NFTManager.MintAllowance = null;
            return;
        }

        // Never start with limits switched on and nowhere to count them.
        if (!Guid.TryParse(dna.OASIS.OASISSystemAccountId, out Guid systemAccount) || systemAccount == Guid.Empty)
            throw new InvalidOperationException("MintLimits.Enabled needs OASIS.OASISSystemAccountId: the mint counters are owned by the system account.");

        NFTManager.MintAllowance = new SubscriptionMintAllowance(HolonManager.Instance, systemAccount, limits, async avatarId =>
        {
            using IServiceScope scope = services.CreateScope();
            var record = await scope.ServiceProvider.GetRequiredService<ISubscriptionService>().GetSubscriptionAsync(avatarId.ToString("D"));
            return NftMintPermission.HasActivePaidPlan(record, DateTime.UtcNow) ? record.PlanId : null;
        }, founderTier: services.GetRequiredService<Founders.FounderHoldings>().TierAsync);
    }
}

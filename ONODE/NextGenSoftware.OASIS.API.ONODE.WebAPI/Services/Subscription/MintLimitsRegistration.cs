using System;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>Sets the monthly mint limits of this API.</summary>
public static class MintLimitsRegistration
{
    public static void Apply(IServiceProvider services, OASISDNA dna)
    {
        MintLimitsConfig limits = dna?.OASIS?.SubscriptionConfig?.MintLimits;
        // The limits are what lets a paid plan mint, so there is no switch. With nowhere to count, nothing counted may mint.
        if (limits == null || !Guid.TryParse(dna.OASIS.OASISSystemAccountId, out Guid systemAccount) || systemAccount == Guid.Empty)
        {
            NFTManager.MintAllowance = new Uncounted();
            return;
        }

        NFTManager.MintAllowance = new SubscriptionMintAllowance(HolonManager.Instance, systemAccount, limits, async avatarId =>
        {
            using IServiceScope scope = services.CreateScope();
            var record = await scope.ServiceProvider.GetRequiredService<ISubscriptionService>().GetSubscriptionAsync(avatarId.ToString("D"));
            return NftMintPermission.HasActivePaidPlan(record, DateTime.UtcNow) ? record.PlanId : null;
        }, founderTier: services.GetRequiredService<Founders.FounderHoldings>().TierAsync);
    }

    private sealed class Uncounted : IMintAllowance
    {
        private static OASISResult<T> Refuse<T>() => new()
        {
            IsError = true, ErrorCount = 1, ErrorCode = NFTManager.MintPlanUnavailableErrorCode,
            Message = "Minting is unavailable: this server has no system account (OASIS.OASISSystemAccountId) to count mints with."
        };

        public Task<OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count, string idempotencyKey,
            string requestFingerprint, bool retrySafe = false) => Task.FromResult(Refuse<MintReserveOutcome>());

        public Task<OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed, string completedResult)
            => Task.FromResult(Refuse<bool>());

        public Task<OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter) => Task.FromResult(Refuse<MintAllowanceView>());
    }
}

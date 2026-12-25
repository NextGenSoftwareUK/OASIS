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
    /// <summary>
    /// The DNA is read at each mint, not once here: the OASIS system account is looked up (and its id filled in) when OASIS
    /// starts, which can be after this runs.
    /// </summary>
    public static void Apply(IServiceProvider services, Func<OASISDNA> dna)
        => NFTManager.MintAllowance = new DeferredMintAllowance(() => Create(services, dna()));

    private static IMintAllowance Create(IServiceProvider services, OASISDNA dna)
    {
        MintLimitsConfig limits = dna?.OASIS?.SubscriptionConfig?.MintLimits;
        // The limits are what lets a paid plan mint, so there is no switch. With nowhere to count, nothing counted may mint.
        if (limits == null || !Guid.TryParse(dna.OASIS.OASISSystemAccountId, out Guid systemAccount) || systemAccount == Guid.Empty)
            return null;

        return new SubscriptionMintAllowance(HolonManager.Instance, systemAccount, limits, async avatarId =>
        {
            using IServiceScope scope = services.CreateScope();
            var record = await scope.ServiceProvider.GetRequiredService<ISubscriptionService>().GetSubscriptionAsync(avatarId.ToString("D"));
            return NftMintPermission.HasActivePaidPlan(record, DateTime.UtcNow) ? record.PlanId : null;
        }, founderTier: services.GetRequiredService<Founders.FounderHoldings>().TierAsync);
    }

    /// <summary>Uses the allowance <paramref name="create"/> makes, once it can make one; until then everything is refused.</summary>
    public sealed class DeferredMintAllowance(Func<IMintAllowance> create) : IMintAllowance
    {
        private readonly IMintAllowance _uncounted = new Uncounted();
        private IMintAllowance _created;

        private IMintAllowance Target => (_created ??= create()) ?? _uncounted;

        public Task<OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count, string idempotencyKey,
            string requestFingerprint, bool retrySafe = false)
            => Target.ReserveAsync(avatarId, meter, count, idempotencyKey, requestFingerprint, retrySafe);

        public Task<OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed, string completedResult)
            => Target.SettleAsync(reservation, minted, provenFailed, completedResult);

        public Task<OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter) => Target.GetAsync(avatarId, meter);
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

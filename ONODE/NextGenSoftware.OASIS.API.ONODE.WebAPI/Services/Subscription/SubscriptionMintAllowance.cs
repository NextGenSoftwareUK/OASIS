using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>The monthly mint allowance of the caller's active paid plan, counted in holons owned by the OASIS system account.</summary>
public sealed class SubscriptionMintAllowance : IMintAllowance
{
    private readonly HolonManager holons;
    private readonly Guid systemAccount;
    private readonly MintLimitsConfig limits;
    private readonly Func<Guid, Task<string>> activePaidPlan;
    private readonly Func<DateTime> clock;

    /// <param name="activePaidPlan">The avatar's plan id when it is paid and active, otherwise null.</param>
    public SubscriptionMintAllowance(HolonManager holons, Guid systemAccount, MintLimitsConfig limits,
        Func<Guid, Task<string>> activePaidPlan, Func<DateTime> utcNow = null)
    {
        this.holons = holons ?? throw new ArgumentNullException(nameof(holons));
        this.systemAccount = systemAccount != Guid.Empty ? systemAccount : throw new ArgumentException("A system account is required.", nameof(systemAccount));
        this.limits = limits ?? throw new ArgumentNullException(nameof(limits));
        this.activePaidPlan = activePaidPlan ?? throw new ArgumentNullException(nameof(activePaidPlan));
        clock = utcNow ?? (() => DateTime.UtcNow);
    }

    private async Task<int> LimitFor(Guid avatarId, MintMeter meter)
    {
        var limit = (await activePaidPlan(avatarId))?.ToLowerInvariant() switch
        {
            "bronze" => limits.Bronze, "silver" => limits.Silver, "gold" => limits.Gold, "enterprise" => limits.Enterprise, _ => limits.Free
        };
        return meter == MintMeter.Compressed ? limit.Compressed : limit.Normal;
    }

    public async Task<OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count, string idempotencyKey, string requestFingerprint)
        => await holons.ReserveMintAsync(avatarId, meter, count, await LimitFor(avatarId, meter), idempotencyKey, requestFingerprint, systemAccount, clock());

    public Task<OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed, string completedResult)
        => holons.SettleMintAsync(reservation, minted, provenFailed, completedResult, systemAccount, clock());

    public async Task<OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter)
        => await holons.GetMintAllowanceAsync(avatarId, meter, await LimitFor(avatarId, meter), systemAccount, clock());
}

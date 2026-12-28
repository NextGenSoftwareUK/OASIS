using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public enum FounderTier { Genesis, CoreBuilder, EarlySupporter }

/// <summary>The monthly mint allowance of the caller's active paid plan, counted in holons owned by the OASIS system account.</summary>
public sealed class SubscriptionMintAllowance : IMintAllowance
{
    private readonly HolonManager holons;
    private readonly Guid systemAccount;
    private readonly MintLimitsConfig limits;
    private readonly Func<Guid, Task<string>> activePaidPlan;
    private readonly Func<DateTime> clock;
    private readonly Func<Guid, Task<OASISResult<FounderTier?>>> founderTier;

    /// <param name="activePaidPlan">The avatar's plan id when it is paid and active, otherwise null.</param>
    public SubscriptionMintAllowance(HolonManager holons, Guid systemAccount, MintLimitsConfig limits,
        Func<Guid, Task<string>> activePaidPlan, Func<DateTime> utcNow = null,
        Func<Guid, Task<OASISResult<FounderTier?>>> founderTier = null)
    {
        this.holons = holons ?? throw new ArgumentNullException(nameof(holons));
        this.systemAccount = systemAccount != Guid.Empty ? systemAccount : throw new ArgumentException("A system account is required.", nameof(systemAccount));
        this.limits = limits ?? throw new ArgumentNullException(nameof(limits));
        this.activePaidPlan = activePaidPlan ?? throw new ArgumentNullException(nameof(activePaidPlan));
        clock = utcNow ?? (() => DateTime.UtcNow);
        this.founderTier = founderTier;
    }

    /// <summary>The limit, and why a Founder part could not be counted when it could not be checked.</summary>
    private async Task<(int Limit, string Unchecked)> LimitFor(Guid avatarId, MintMeter meter)
    {
        string plan = await activePaidPlan(avatarId);
        var held = founderTier == null || !limits.Founders.Enabled ? null : await founderTier(avatarId);
        return (Limit(limits, plan, held is { IsError: false } ? held.Result : null, meter), held is { IsError: true } ? held.Message : null);
    }

    /// <summary>The month's limit for a paid plan (null when none is active) and a Founder tier (null when none).</summary>
    public static int Limit(MintLimitsConfig limits, string paidPlan, FounderTier? tier, MintMeter meter)
    {
        MonthlyMintLimit Of(string plan) => plan?.ToLowerInvariant() switch
        {
            "bronze" => limits.Bronze, "silver" => limits.Silver, "gold" => limits.Gold, "enterprise" => limits.Enterprise, _ => limits.Free
        };
        int Value(MonthlyMintLimit limit) => meter == MintMeter.Compressed ? limit.Compressed : limit.Normal;
        var paid = Value(Of(paidPlan));
        var grant = !limits.Founders.Enabled ? null : tier switch
        {
            FounderTier.Genesis => limits.Founders.Genesis, FounderTier.CoreBuilder => limits.Founders.CoreBuilder,
            FounderTier.EarlySupporter => limits.Founders.EarlySupporter, _ => null
        };
        if (grant == null) return paid;
        var free = 0;
        if (grant.FreePlan != null)
            free = (meter == MintMeter.Normal ? grant.FreePlanNormal : grant.FreePlanCompressed) ?? Value(Of(grant.FreePlan));
        // A plan the holder pays for is never reduced by the grant; the free plan is never added to it.
        return Math.Max(paid, free) + (meter == MintMeter.Compressed ? grant.ExtraCompressed : grant.ExtraNormal);
    }

    /// <summary>The month's request limit: the higher of the paid plan's and the grant's; -1 is unlimited.</summary>
    public static int RequestLimit(MintLimitsConfig limits, int paidOrFreePlanLimit, FounderTier? tier)
        => limits.Founders.Enabled && tier == FounderTier.Genesis && paidOrFreePlanLimit >= 0
           && limits.Founders.Genesis.FreePlanRequests is { } granted
            ? Math.Max(paidOrFreePlanLimit, granted) : paidOrFreePlanLimit;

    public async Task<OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count, string idempotencyKey, string requestFingerprint, bool retrySafe = false)
    {
        var (limit, unverified) = await LimitFor(avatarId, meter);
        var reserved = await holons.ReserveMintAsync(avatarId, meter, count, limit, idempotencyKey, requestFingerprint, systemAccount, clock(), retrySafe);
        // The paid plan still works; a refusal says that the Founder part was not counted.
        if (reserved.IsError && unverified != null)
            reserved.Message = $"{reserved.Message} {unverified}";
        return reserved;
    }

    public Task<OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed, string completedResult)
        => holons.SettleMintAsync(reservation, minted, provenFailed, completedResult, systemAccount, clock());

    public async Task<OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter)
        => await holons.GetMintAllowanceAsync(avatarId, meter, (await LimitFor(avatarId, meter)).Limit, systemAccount, clock());
}

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

internal sealed record AccountClosureLedgerSnapshot(SubscriptionRecord Subscription,
    bool HasOwnedApplications, bool HasUnsettledUsage, bool HasUnbilledCharges, bool HasUnresolvedStatements, bool HasUnresolvedCheckouts);

public sealed partial class MongoSubscriptionUsageRepository
{
    private const string CheckoutSlotPrefix = "checkout-slot:";

    // A read snapshot, not permission to delete. Closure must linearize admission and
    // revalidate these conditions before committing any irreversible account changes.
    internal Task<AccountClosureLedgerSnapshot> ReadAccountClosureLedgerAsync(Guid avatarId, CancellationToken token)
    {
        if (avatarId == Guid.Empty) throw new ArgumentException("An authenticated avatar is required.", nameof(avatarId));
        var actor = avatarId.ToString("D");
        return ReadAsync((session, ct) => ReadAccountClosureLedgerInSessionAsync(session, actor, ct), token);
    }

    private async Task<AccountClosureLedgerSnapshot> ReadAccountClosureLedgerInSessionAsync(
        LedgerSession session, string actor, CancellationToken token)
    {
        string scope = OverageScope, ownerKey = "|" + actor + "|";
        var subscription = await session.GetAsync(LedgerKinds.Subscriptions, actor, token);
        var ownedApps = await session.AnyAsync(LedgerKinds.AppAccounts,
            row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OwnerAvatarIds).Contains(ownerKey), token);
        var unsettled = await session.AnyAsync(LedgerKinds.UsageEvents, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == actor &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != "settled" && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != "expired" &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != PlatformExposed && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != PlatformSettled, token);
        var unbilled = await session.AnyAsync(LedgerKinds.UsageEvents, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == actor &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "settled" &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.PaidOveragePricingVersion) != "" &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.BillingStatementId) == "" &&
            CosmicQueryMetadata.Value<bool>(row, LedgerKeys.PersonalOverageCharge), token);
        var statements = await session.AnyAsync(LedgerKinds.OverageStatements, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == actor &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Scope) == scope &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.State) != "paid" && CosmicQueryMetadata.Value<string>(row, LedgerKeys.State) != "void" &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.State) != "uncollectible", token);
        // A requested checkout is unresolved until its closed acknowledgement row exists.
        bool unresolvedCheckout = false;
        foreach (var requested in await RequestedCheckoutsAsync(session, actor, token))
            if (await session.GetAsync(LedgerKinds.BillingAudit, requested.Text("ClosedEventId"), token) == null) { unresolvedCheckout = true; break; }
        return new AccountClosureLedgerSnapshot(subscription, ownedApps, unsettled, unbilled, statements, unresolvedCheckout);
    }

    private static Task<System.Collections.Generic.List<LedgerDocument>> RequestedCheckoutsAsync(LedgerSession session, string avatarId, CancellationToken token) =>
        session.FindAsync(LedgerKinds.BillingAudit, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == avatarId &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Kind) == "checkout-requested", track: false, token: token);
}

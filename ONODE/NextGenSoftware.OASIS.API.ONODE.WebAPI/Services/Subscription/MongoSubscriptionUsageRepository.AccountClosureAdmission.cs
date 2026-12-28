using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed partial class MongoSubscriptionUsageRepository
{
    // Called by the closure service after canonical external prerequisite checks.
    // This closes new billing admission; it does not delete an avatar or its stores.
    internal Task<bool> CloseBillingAdmissionAsync(Guid avatarId, Guid operationId,
        AccountClosureLedgerSnapshot verified, CancellationToken token)
    {
        if (avatarId == Guid.Empty || operationId == Guid.Empty || verified == null)
            throw new ArgumentException("Verified account and closure identities are required.");
        var actor = avatarId.ToString("D");
        var operation = operationId.ToString("D");
        if (verified.Subscription != null && verified.Subscription.UserId != actor)
            throw new ArgumentException("The verified billing snapshot belongs to another account.");
        return TransactAsync(async (session, ct) =>
        {
            await EnsureOpeningBalanceAsync(session, ct);
            var snapshot = await ReadAccountClosureLedgerInSessionAsync(session, actor, ct);
            var account = snapshot.Subscription;
            if (account?.AccountClosureOperationId == operation && account.AccountClosureStartedAtUtc.HasValue)
                return true;
            if (account?.IsBillingAdmissionOpen == false)
                throw new SubscriptionUsageConflictException("Another account closure already owns billing admission.");
            var prior = verified.Subscription;
            if ((account == null) != (prior == null) || account != null &&
                (account.UserId != actor || account.AuthorizationVersion != prior.AuthorizationVersion ||
                 account.PaidOveragePreferenceVersion != prior.PaidOveragePreferenceVersion || account.PlanId != prior.PlanId ||
                 account.Status != prior.Status || account.StripeCustomerId != prior.StripeCustomerId ||
                 account.StripeSubscriptionId != prior.StripeSubscriptionId || account.CurrentPeriodEnd != prior.CurrentPeriodEnd))
                throw new SubscriptionUsageConflictException("Billing changed during closure review. Refresh the account dependencies.");
            if (snapshot.HasOwnedApplications || snapshot.HasUnsettledUsage || snapshot.HasUnbilledCharges ||
                snapshot.HasUnresolvedStatements || snapshot.HasUnresolvedCheckouts)
                throw new SubscriptionUsageConflictException("Resolve owned applications, outstanding usage, charges and checkouts before closing the account.");
            if (account?.StripeSubscriptionId != null && account.Status is not ("canceled" or "incomplete_expired"))
                throw new SubscriptionUsageConflictException("The stored subscription has not confirmed cancellation.");
            var slotId = CheckoutSlotPrefix + actor;
            var slot = await session.GetAsync(LedgerKinds.BillingAudit, slotId, ct);
            if (slot != null && (slot.Text("UserId") != actor || slot.Has("ActiveOperationId") ||
                slot.Has("AccountClosureOperationId") || slot.Has("AccountClosureStartedAtUtc")))
                throw new SubscriptionUsageConflictException("Checkout admission is reserved or its closure state conflicts.");
            var now = _time.GetUtcNow().UtcDateTime;
            var created = account == null;
            account ??= new SubscriptionRecord { UserId = actor, PlanId = "free", Status = "closed", CreatedAt = now };
            account.AccountClosureOperationId = operation;
            account.AccountClosureStartedAtUtc = now;
            account.AuthorizationVersion = checked(account.AuthorizationVersion + 1);
            account.PaidOveragePreferenceVersion = checked(account.PaidOveragePreferenceVersion + 1);
            account.PayAsYouGoEnabled = false;
            account.UpdatedAt = now;
            if (created) session.Insert(LedgerKinds.Subscriptions, account); else session.Replace(LedgerKinds.Subscriptions, account);
            if (slot == null)
                slot = session.Insert(LedgerKinds.BillingAudit, Evidence(slotId, "checkout-reservation", actor, now));
            slot.Set("AccountClosureOperationId", operation).Set("AccountClosureStartedAtUtc", now).Set("OccurredAtUtc", now);
            session.Replace(LedgerKinds.BillingAudit, slot);
            session.Insert(LedgerKinds.BillingAudit, Evidence("account-closure:" + operation, "account-billing-admission-closed", actor, now,
                null, ("OperationId", operation)));
            return true;
        }, token);
    }
}

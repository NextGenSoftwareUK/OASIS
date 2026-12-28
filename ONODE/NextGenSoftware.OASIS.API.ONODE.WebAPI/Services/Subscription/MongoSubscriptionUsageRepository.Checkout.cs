using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed partial class MongoSubscriptionUsageRepository : ISubscriptionCheckoutJournal
{
    private static string CheckoutEventId(string operation, string kind) => "checkout:" + operation + ":" + kind;

    private static void ValidateCheckoutIdentity(string avatar, string operation)
    {
        if (!Guid.TryParseExact(avatar, "D", out var actor) || actor == Guid.Empty ||
            !Guid.TryParseExact(operation, "D", out var id) || id == Guid.Empty)
            throw new ArgumentException("Canonical account and checkout operation identities are required.");
    }

    public async Task<string> BeginCheckoutAsync(string avatarId, string planId, CancellationToken token)
    {
        var operation = Guid.NewGuid().ToString("D");
        ValidateCheckoutIdentity(avatarId, operation);
        if (string.IsNullOrWhiteSpace(planId)) throw new ArgumentException("A checkout plan is required.", nameof(planId));
        try
        {
            await TransactAsync(async (session, ct) =>
            {
                await EnsureOpeningBalanceAsync(session, ct);
                var slotId = CheckoutSlotPrefix + avatarId;
                var slot = await session.GetAsync(LedgerKinds.BillingAudit, slotId, ct);
                if (slot != null && slot.Text("UserId") != avatarId)
                    throw new InvalidOperationException("The checkout reservation has conflicting account identity.");
                if (slot != null && (slot.Has("AccountClosureOperationId") || slot.Has("AccountClosureStartedAtUtc")))
                    throw new CheckoutReservationException("ACCOUNT_CLOSING", "Billing admission is closed for this account.");
                if (slot != null && slot.Has("ActiveOperationId"))
                    throw new CheckoutReservationException("CHECKOUT_ALREADY_PENDING",
                        "Review your unfinished checkout before starting another payment.");
                // One mutable reservation projection per account serializes creation.
                // Requested/created/closed event rows remain immutable audit evidence.
                var now = _time.GetUtcNow().UtcDateTime;
                if (slot == null) slot = session.Insert(LedgerKinds.BillingAudit, Evidence(slotId, "checkout-reservation", avatarId, now));
                slot.Set("ActiveOperationId", operation).Set("OccurredAtUtc", now);
                session.Replace(LedgerKinds.BillingAudit, slot);
                session.Insert(LedgerKinds.BillingAudit, Evidence(CheckoutEventId(operation, "requested"), "checkout-requested", avatarId, now, null,
                    ("CheckoutOperationId", operation), ("PlanId", planId),
                    ("CreatedEventId", CheckoutEventId(operation, "created")), ("ClosedEventId", CheckoutEventId(operation, "closed"))));
                return true;
            }, token);
        }
        catch (SubscriptionUsageConflictException cause) when (cause.Message.StartsWith(LedgerStore.ContendedCode, StringComparison.Ordinal))
        {
            throw new CheckoutReservationException("CHECKOUT_RESERVATION_CONFLICT",
                "A concurrent checkout reservation conflicted. Review unfinished checkouts before trying again.", cause);
        }
        return operation;
    }

    public Task<IReadOnlyList<PendingSubscriptionCheckout>> GetPendingCheckoutsAsync(string avatarId, CancellationToken token)
    {
        if (!Guid.TryParseExact(avatarId, "D", out var actor) || actor == Guid.Empty)
            throw new ArgumentException("An authenticated account is required.", nameof(avatarId));
        return ReadAsync(async (session, ct) =>
        {
            var pending = new List<PendingSubscriptionCheckout>();
            foreach (var requested in await RequestedCheckoutsAsync(session, avatarId, ct))
            {
                if (await session.GetAsync(LedgerKinds.BillingAudit, requested.Text("ClosedEventId"), ct) != null) continue;
                var acknowledgement = await session.GetAsync(LedgerKinds.BillingAudit, requested.Text("CreatedEventId"), ct);
                pending.Add(new PendingSubscriptionCheckout(requested.Text("CheckoutOperationId"), requested.Text("PlanId"),
                    requested.Time("OccurredAtUtc").Value, acknowledgement?.Text("StripeSessionId")));
            }
            return (IReadOnlyList<PendingSubscriptionCheckout>)pending.ToArray();
        }, token);
    }

    public Task RecordCheckoutSessionAsync(string avatarId, string operationId, string stripeSessionId, CancellationToken token)
        => AppendCheckoutAcknowledgementAsync(avatarId, operationId, stripeSessionId, false, token);

    // Call only after canonical Stripe expiry or confirmed subscription persistence.
    public Task CloseCheckoutAsync(string avatarId, string operationId, string stripeSessionId, CancellationToken token)
        => AppendCheckoutAcknowledgementAsync(avatarId, operationId, stripeSessionId, true, token);

<<<<<<< ../m3/MongoSubscriptionUsageRepository.Checkout.cs.ours
    public async Task ReleaseCheckoutAsync(string avatarId, string operationId, CancellationToken token)
    {
        ValidateCheckoutIdentity(avatarId, operationId);
        using var session = await _client.StartSessionAsync(cancellationToken: token);
        session.StartTransaction(new TransactionOptions(readConcern: ReadConcern.Snapshot,
            readPreference: ReadPreference.Primary, writeConcern: WriteConcern.WMajority));
        var requested = await BillingAudit.Find(session, new BsonDocument("_id", CheckoutEventId(operationId, "requested")))
            .SingleOrDefaultAsync(token);
        if (requested == null || requested["UserId"].AsString != avatarId)
            throw new InvalidOperationException("The checkout request does not belong to this account.");
        if (await BillingAudit.Find(session, new BsonDocument("_id", CheckoutEventId(operationId, "created"))).AnyAsync(token))
            throw new InvalidOperationException("A checkout with a provider session cannot be released; close it from its provider state.");
        // The closed row is immutable evidence that this operation ended without a provider session.
        await BillingAudit.InsertOneAsync(session, new BsonDocument {
            { "_id", CheckoutEventId(operationId, "closed") }, { "Kind", "checkout-closed" }, { "UserId", avatarId },
            { "CheckoutOperationId", operationId }, { "StripeSessionId", BsonNull.Value }, { "Released", true },
            { "OccurredAtUtc", _time.GetUtcNow().UtcDateTime }
        }, cancellationToken: token);
        await BillingAudit.UpdateOneAsync(session,
            new BsonDocument { { "_id", "checkout-slot:" + avatarId }, { "ActiveOperationId", operationId } },
            Builders<BsonDocument>.Update.Unset("ActiveOperationId").Set("OccurredAtUtc", _time.GetUtcNow().UtcDateTime),
            cancellationToken: token);
        await session.CommitTransactionAsync(token);
    }

    private async Task AppendCheckoutAcknowledgementAsync(string avatar, string operation, string providerSession,
=======
    private Task AppendCheckoutAcknowledgementAsync(string avatar, string operation, string providerSession,
>>>>>>> ../m3/MongoSubscriptionUsageRepository.Checkout.cs.theirs
        bool close, CancellationToken token)
    {
        ValidateCheckoutIdentity(avatar, operation);
        if (string.IsNullOrWhiteSpace(providerSession) || !providerSession.StartsWith("cs_", StringComparison.Ordinal))
            throw new ArgumentException("A canonical Stripe session identity is required.", nameof(providerSession));
        return TransactAsync(async (session, ct) =>
        {
            var requested = await session.GetAsync(LedgerKinds.BillingAudit, CheckoutEventId(operation, "requested"), ct);
            if (requested == null || requested.Text("UserId") != avatar)
                throw new InvalidOperationException("The checkout request does not belong to this account.");
            var slot = await session.GetAsync(LedgerKinds.BillingAudit, CheckoutSlotPrefix + avatar, ct);
            var ownsReservation = slot != null && slot.Text("UserId") == avatar && slot.Has("ActiveOperationId") &&
                slot.Text("ActiveOperationId") == operation;
            // Signed webhook reconciliation may supply the acknowledged session even if
            // the original HTTP response was lost. It uses the same immutable identity.
            var closedAlreadyRecorded = false;
            foreach (var kind in close ? new[] { "created", "closed" } : new[] { "created" })
            {
                var id = CheckoutEventId(operation, kind);
                var existing = await session.GetAsync(LedgerKinds.BillingAudit, id, ct);
                if (existing != null)
                {
                    if (existing.Text("UserId") != avatar || existing.Text("StripeSessionId") != providerSession)
                        throw new InvalidOperationException("The checkout operation has conflicting provider acknowledgement.");
                    if (kind == "closed") closedAlreadyRecorded = true;
                    continue;
                }
                if (!ownsReservation)
                    throw new InvalidOperationException("The checkout acknowledgement does not own the active reservation.");
                session.Insert(LedgerKinds.BillingAudit, Evidence(id, "checkout-" + kind, avatar, _time.GetUtcNow().UtcDateTime, null,
                    ("CheckoutOperationId", operation), ("StripeSessionId", providerSession)));
            }
            if (close && ownsReservation)
            {
                if (closedAlreadyRecorded)
                    throw new InvalidOperationException("A closed checkout still owns an active reservation.");
                slot.Set("ActiveOperationId", null).Set("OccurredAtUtc", _time.GetUtcNow().UtcDateTime);
                session.Replace(LedgerKinds.BillingAudit, slot);
            }
            // Replaying an already-closed operation must never release a newer reservation.
            return true;
        }, token);
    }
}

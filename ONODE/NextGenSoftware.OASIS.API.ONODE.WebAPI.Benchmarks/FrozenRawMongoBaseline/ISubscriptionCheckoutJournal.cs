// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/ISubscriptionCheckoutJournal.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline;

public sealed record PendingSubscriptionCheckout(string OperationId, string PlanId, DateTime RequestedAtUtc, string StripeSessionId);

public sealed class CheckoutReservationException(string code, string message, Exception cause = null)
    : InvalidOperationException(message, cause)
{
    public string Code { get; } = code;
}

public interface ISubscriptionCheckoutJournal
{
    Task<IReadOnlyList<PendingSubscriptionCheckout>> GetPendingCheckoutsAsync(string avatarId, CancellationToken token);
    Task<string> BeginCheckoutAsync(string avatarId, string planId, CancellationToken token);
    Task RecordCheckoutSessionAsync(string avatarId, string operationId, string stripeSessionId, CancellationToken token);
    Task CloseCheckoutAsync(string avatarId, string operationId, string stripeSessionId, CancellationToken token);
}

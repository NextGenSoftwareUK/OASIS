// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/ISubscriptionBillingRepository.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline
{
    public interface ISubscriptionBillingRepository
    {
        Task<SubscriptionRecord> GetSubscriptionAsync(string userId, CancellationToken cancellationToken = default);
        Task<SubscriptionRecord> FindSubscriptionAsync(string stripeId, bool customer, CancellationToken cancellationToken = default);
        Task SaveSubscriptionAsync(SubscriptionRecord record, CancellationToken cancellationToken = default);
        Task SetPayAsYouGoAsync(string userId, bool enabled, CancellationToken cancellationToken = default);
        Task SetPaidOverageConsentAsync(string userId,PersonalBillingPayerSnapshot verifiedPayer,string pricingVersion,string pricingSha256,decimal monthlyLimitUsd,CancellationToken cancellationToken=default);
        Task<List<OrderRecord>> GetOrdersAsync(string userId, CancellationToken cancellationToken = default);
        Task AddOrderAsync(OrderRecord order, CancellationToken cancellationToken = default);
        Task<bool> ApplyStripeEventAsync(string eventId, string sourceFingerprint, string userId, DateTime eventCreatedAtUtc,
            Func<CancellationToken, Task<SubscriptionRecord>> fetchCanonicalSubscription, OrderRecord invoice, CancellationToken cancellationToken = default);
    }
}

// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/SubscriptionBillingPortal.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Stripe;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline;

public sealed record SubscriptionPortalSession(string Id, string Url);
public interface ISubscriptionBillingPortal
{
    Task<SubscriptionPortalSession> CreateAsync(SubscriptionRecord subscription, string returnUrl, CancellationToken token);
}
public sealed class StripeSubscriptionBillingPortal(IConfiguration configuration) : ISubscriptionBillingPortal
{
    public const string ApplicationMarker = "oasis-subscriptions";
    public async Task<SubscriptionPortalSession> CreateAsync(SubscriptionRecord subscription, string returnUrl, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(subscription?.StripeCustomerId))
            throw new InvalidOperationException("This subscriber has no Stripe billing account.");
        string secretKey = SubscriptionStripeConfiguration.SecretKey(configuration);
        if (string.IsNullOrWhiteSpace(secretKey))
            throw new InvalidOperationException("Billing management is unavailable because Stripe is not configured.");

        var client = new StripeClient(secretKey);
        var configurations=await new Stripe.BillingPortal.ConfigurationService(client).ListAsync(
            new Stripe.BillingPortal.ConfigurationListOptions { Active=true, Limit=100 }, cancellationToken:token);
        var matching=configurations.Data.Where(item=>item.Metadata?.GetValueOrDefault("oasis_application")==ApplicationMarker).ToList();
        if(matching.Count!=1)throw new InvalidOperationException("Configure exactly one active OASIS subscription customer portal in Stripe (metadata oasis_application=oasis-subscriptions).");
        var session=await new Stripe.BillingPortal.SessionService(client).CreateAsync(new Stripe.BillingPortal.SessionCreateOptions {
            Customer=subscription.StripeCustomerId, Configuration=matching[0].Id, ReturnUrl=returnUrl
        }, cancellationToken:token);
        return new SubscriptionPortalSession(session.Id,session.Url);
    }
}

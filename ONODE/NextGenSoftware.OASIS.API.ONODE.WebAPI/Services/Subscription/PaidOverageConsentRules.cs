using System;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>Rules shared by every store of paid-overage consent.</summary>
public static class PaidOverageConsentRules
{
    /// <summary>
    /// A subscriber whose overage statement failed to collect stays blocked until that statement is paid or written off.
    /// Consenting again, or moving between plans, never clears the block.
    /// </summary>
    public static void RequireNoFailedPayment(SubscriptionRecord subscription)
    {
        if (subscription?.OveragePaymentBlocked == true)
            throw new SubscriptionUsageConflictException("Resolve the failed overage payment before enabling additional usage.");
    }
}

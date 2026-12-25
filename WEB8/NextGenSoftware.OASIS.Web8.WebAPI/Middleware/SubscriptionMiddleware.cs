using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.WebHost;

namespace NextGenSoftware.OASIS.Web8.WebAPI.Middleware
{
    /// <summary>Service-owned request measurement policy. WEB4 owns all quota and billing decisions.</summary>
    public static class SubscriptionPolicy
    {
        public static UsageEndpointPolicy Resolve(HttpContext context)
            => IncludedRequestPolicy.Resolve(context, "web8-included-request-v1");
    }
}

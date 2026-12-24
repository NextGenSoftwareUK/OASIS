using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// The per-client limit on forgot-password requests. Each request starts account work on the server after its reply, and
    /// no reply reports on it, so one client address gets only <see cref="PermitsPerMinute"/> a minute. The REST routes name
    /// <see cref="PolicyName"/>; Startup registers <see cref="Partition"/> under it.
    /// </summary>
    public static class ForgotPasswordRateLimit
    {
        /// <summary>The name the policy is registered and enabled under.</summary>
        public const string PolicyName = "forgot-password";

        /// <summary>How many forgot-password requests one client address may make in a minute.</summary>
        public const int PermitsPerMinute = 5;

        /// <summary>One fixed one-minute window per client address, with no queue: a request over the limit is answered 429.</summary>
        public static RateLimitPartition<string> Partition(HttpContext context)
        {
            var address = (NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(context) ?? string.Empty);
            return RateLimitPartition.GetFixedWindowLimiter(address.Length == 0 ? "unknown" : address,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = PermitsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
        }
    }
}

using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware
{
    /// <summary>
    /// Resolves the calling app once per request: the X-OASIS-App-Id and X-OASIS-App-Key pair checked against the app accounts
    /// (<see cref="VerifiedAppIdentity"/>). The verified id, or null, becomes OASISRequestContext.AppId for the rest of the
    /// request; the bare header is never used as an app.
    /// </summary>
    public sealed class VerifiedAppIdentityMiddleware
    {
        private readonly RequestDelegate _next;

        public VerifiedAppIdentityMiddleware(RequestDelegate next) => _next = next;

        public async Task InvokeAsync(HttpContext context)
        {
            string appId = null;
            // Only a request that names an app needs the app accounts, so only it depends on their store.
            var headers = context.Request.Headers;
            if (headers.ContainsKey(AppAccountRules.AppIdHeader) && headers.ContainsKey(AppAccountRules.AppKeyHeader))
            {
                try
                {
                    appId = await VerifiedAppIdentity.ResolveAsync(
                        context, context.RequestServices.GetService<IAppAccountRepository>(), context.RequestAborted);
                }
                // Refused rather than served as no app: the call would be charged and checked as someone other than its app.
                catch (Exception exception) when (exception is SubscriptionStoreUnavailableException or MongoException or TimeoutException)
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    context.Response.Headers["Retry-After"] = "5";
                    await context.Response.WriteAsJsonAsync(new
                    {
                        isError = true, code = "APP_IDENTITY_UNAVAILABLE",
                        message = "The app's key cannot be checked just now. Please try again shortly."
                    }, context.RequestAborted);
                    return;
                }
            }
            OASISRequestContext.AppId = appId;
            await _next(context);
        }
    }
}

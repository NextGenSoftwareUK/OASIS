using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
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
            OASISRequestContext.AppId = await VerifiedAppIdentity.ResolveAsync(
                context.Request.Headers, context.RequestServices.GetService<IAppAccountRepository>(), context.RequestAborted);
            await _next(context);
        }
    }
}

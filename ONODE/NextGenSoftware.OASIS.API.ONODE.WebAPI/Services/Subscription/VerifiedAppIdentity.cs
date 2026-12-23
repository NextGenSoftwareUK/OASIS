using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    /// <summary>
    /// Which app a request is from, as far as the server can tell. The X-OASIS-App-Id header is only a claim; an app is
    /// identified when its id AND its key (X-OASIS-App-Key) check out against the app accounts. The request pipeline resolves
    /// it once per request (<see cref="Middleware.VerifiedAppIdentityMiddleware"/>) into Core's OASISRequestContext.AppId, and
    /// everything that acts per app reads only that value: the second sign-in step, sealed history, version purge scheduling,
    /// the access log and the purge audit. A client therefore cannot change any of them by sending, omitting or altering
    /// the header; a header without a matching key is no app at all.
    /// </summary>
    public static class VerifiedAppIdentity
    {
        private const string CacheItemKey = "OASIS.VerifiedAppAccount";

        /// <summary>
        /// The app account for the app headers of this request, looked up once: the middleware, the usage authority and the
        /// subscription controller all call this, so a metered request reads the app account once, not two or three times.
        /// Null when the headers do not name an enabled app with the right key.
        /// </summary>
        public static async Task<AppAccountRecord> VerifyOncePerRequestAsync(HttpContext context, IAppAccountRepository apps, CancellationToken cancellation)
        {
            var headers = context.Request.Headers;
            string id = headers.TryGetValue(AppAccountRules.AppIdHeader, out var i) ? i.ToString() : string.Empty;
            string key = headers.TryGetValue(AppAccountRules.AppKeyHeader, out var k) ? k.ToString() : string.Empty;
            if (context.Items.TryGetValue(CacheItemKey, out var cached) && cached is ValueTuple<string, string, AppAccountRecord> hit
                && hit.Item1 == id && hit.Item2 == key)
                return hit.Item3;
            var account = apps == null ? null : await apps.VerifyAppCredentialAsync(id, key, cancellation);
            context.Items[CacheItemKey] = (id, key, account);
            return account;
        }

        /// <summary>As <see cref="ResolveAsync(IHeaderDictionary, IAppAccountRepository, CancellationToken)"/>, sharing the request's single lookup.</summary>
        public static async Task<string> ResolveAsync(HttpContext context, IAppAccountRepository apps, CancellationToken cancellation)
        {
            if (apps == null || !context.Request.Headers.ContainsKey(AppAccountRules.AppIdHeader) || !context.Request.Headers.ContainsKey(AppAccountRules.AppKeyHeader))
                return null;
            return (await VerifyOncePerRequestAsync(context, apps, cancellation))?.AppId;
        }

        /// <summary>The verified app id, or null (no app credentials, a wrong key, a disabled app, or no app accounts on this node).</summary>
        public static async Task<string> ResolveAsync(IHeaderDictionary headers, IAppAccountRepository apps, CancellationToken cancellation)
        {
            if (apps == null || headers == null)
                return null;
            if (!headers.TryGetValue(AppAccountRules.AppIdHeader, out var id) || !headers.TryGetValue(AppAccountRules.AppKeyHeader, out var key))
                return null;
            var account = await apps.VerifyAppCredentialAsync(id.ToString(), key.ToString(), cancellation);
            return account?.AppId;
        }
    }
}

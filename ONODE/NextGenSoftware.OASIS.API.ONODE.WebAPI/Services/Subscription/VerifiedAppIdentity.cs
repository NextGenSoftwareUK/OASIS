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

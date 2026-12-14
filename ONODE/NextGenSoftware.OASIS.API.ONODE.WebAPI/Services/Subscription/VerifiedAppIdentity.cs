using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    /// <summary>
    /// Which app a request is from, as far as the server can tell. The X-OASIS-App-Id header is only a claim; an app is
    /// identified when its id AND its key (X-OASIS-App-Key) check out against the app accounts. Only that verified id is given
    /// to Core (OASISRequestContext.AppId), where it decides whether a sign-in needs the second step, so a client cannot change
    /// the outcome by sending, omitting or altering the header.
    /// </summary>
    public static class VerifiedAppIdentity
    {
        /// <summary>The verified app id, or null (no app credentials, a wrong key, a disabled app, or nothing to decide).</summary>
        public static async Task<string> ResolveAsync(IHeaderDictionary headers, IAppAccountRepository apps, MfaSettings mfa, CancellationToken cancellation)
        {
            // The app only matters to the second-step policy, and only when that policy is limited to listed apps.
            if (apps == null || mfa == null || !mfa.Enabled || mfa.Apps == null || mfa.Apps.Count == 0)
                return null;
            if (!headers.TryGetValue(AppAccountRules.AppIdHeader, out var id) || !headers.TryGetValue(AppAccountRules.AppKeyHeader, out var key))
                return null;
            var account = await apps.VerifyAppCredentialAsync(id.ToString(), key.ToString(), cancellation);
            return account?.AppId;
        }
    }
}

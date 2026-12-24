using System;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>Reads the existing validated request avatar; never trusts an acting-identity argument or resource owner.</summary>
    public static class AuthenticatedRequestAvatar
    {
        /// <summary>True when <paramref name="claimed"/> is the signed-in avatar. RPC requests that carry an avatar id are served only for the caller.</summary>
        public static bool IsCaller(HttpContext? context, Guid claimed) =>
            claimed != Guid.Empty && context?.Items["Avatar"] is IAvatar avatar && avatar.Id == claimed;

        /// <summary>Throws unless <paramref name="claimed"/> is the signed-in avatar; the one check GraphQL resolvers that take an avatar id use.</summary>
        public static Guid RequireMatching(HttpContext? context, Guid claimed)
        {
            if (!IsCaller(context, claimed))
                throw new InvalidOperationException("The avatar id must be the signed-in avatar.");
            return claimed;
        }

        public static Guid RequireId(HttpContext? context)
        {
            if (context?.Items["Avatar"] is not IAvatar avatar || avatar.Id == Guid.Empty)
                throw new InvalidOperationException("The authenticated request avatar is unavailable.");
            return avatar.Id;
        }
    }
}

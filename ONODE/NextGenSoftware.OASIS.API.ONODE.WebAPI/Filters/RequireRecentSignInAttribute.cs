using System;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters
{
    /// <summary>
    /// For actions a session alone must not do, such as reading a wallet's private key or deleting an account: the caller must
    /// have signed in within the last few minutes (the token's auth_time claim; a token refresh does not renew it). Signing in
    /// applies the avatar's second step, so a recent sign-in covers it.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RequireRecentSignInAttribute : Attribute, IAuthorizationFilter
    {
        public const string ErrorCode = "RECENT_SIGN_IN_REQUIRED";
        public const string Refusal = "For your security, sign in again to do this.";

        public static bool IsRecent(ClaimsPrincipal user)
            => long.TryParse(user?.FindFirst("auth_time")?.Value, out long seconds) &&
               AvatarManager.IsRecentSignIn(DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime, DateTime.UtcNow);

        public static OASISResult<T> Refused<T>() => new() { IsError = true, ErrorCode = ErrorCode, Message = Refusal };

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            if (!IsRecent(context.HttpContext.User))
                context.Result = new ObjectResult(Refused<bool>()) { StatusCode = 401 };
        }
    }
}

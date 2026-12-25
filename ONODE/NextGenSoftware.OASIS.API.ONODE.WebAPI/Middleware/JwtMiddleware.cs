using System;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware
{
    public class JwtMiddleware
    {
        public const string ValidatedPrincipalKey = "OASIS.ValidatedPrincipal";
        public const string AuthenticationErrorItemKey = "OASIS.AuthenticationError";
        private readonly RequestDelegate _next;
        private readonly ILogger<JwtMiddleware> _logger;
        public JwtMiddleware(RequestDelegate next, ILogger<JwtMiddleware> logger) { _next = next; _logger = logger; }

        public async Task Invoke(HttpContext context)
        {
            var headers = context.Request.Headers.Authorization;
            if (context.WebSockets.IsWebSocketRequest && context.Request.Path.StartsWithSegments("/ws/onode"))
            {
                string credential = null;
                foreach (var protocol in context.WebSockets.WebSocketRequestedProtocols)
                {
                    if (!protocol.StartsWith("oasis-jwt.", StringComparison.Ordinal)) continue;
                    if (credential != null || headers.Count != 0)
                    { LogRefused(context, "INVALID_AUTHORIZATION_HEADER", "A single WebSocket bearer credential is required.", null); await Reject(context, 401, "INVALID_AUTHORIZATION_HEADER", "A single WebSocket bearer credential is required."); return; }
                    credential = protocol.Substring("oasis-jwt.".Length);
                }
                if (credential != null)
                    headers = new Microsoft.Extensions.Primitives.StringValues("Bearer " + credential);
            }
            if (headers.Count == 0) { await _next(context); return; }
            if (headers.Count != 1 || !AuthenticationHeaderValue.TryParse(headers[0], out var header) ||
                !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(header.Parameter))
            { LogRefused(context, "INVALID_AUTHORIZATION_HEADER", "A single Bearer authorization value is required.", null); await Reject(context, 401, "INVALID_AUTHORIZATION_HEADER", "A single Bearer authorization value is required."); return; }
            context.User = new ClaimsPrincipal(new ClaimsIdentity());
            context.Items.Remove(ValidatedPrincipalKey);
            context.Items.Remove(AuthenticationErrorItemKey);
            context.Items.Remove("Avatar");
            context.Items.Remove("AvatarId");
            OASISRequestContext.CurrentAvatar = null;
            OASISRequestContext.CurrentAvatarId = null;
            OASISRequestContext.AvatarRoutingOverrides = null;
            OASISRequestContext.PaidPlanCheck = null;
            ClaimsPrincipal principal;
            try
            {
                var security = OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.Security;
                principal = OasisJwtValidation.Validate(header.Parameter, security?.SecretKey, security?.Oidc?.Issuer);
            }
            catch (Exception ex) when (ex is SecurityTokenException || ex is ArgumentException || ex is InvalidOperationException)
            {
                // Authentication policy belongs to the endpoint/filter. Continuing without an authenticated
                // principal lets the HyperDrive exchange validate its signed offline-session grant while
                // authorized bearer-only endpoints are still rejected by their authorization filter.
                // The exception text can quote the token, so only its type is recorded or logged.
                const string invalid = "The bearer token failed validation.";
                context.Items[AuthenticationErrorItemKey] = invalid;
                LogRefused(context, "TOKEN_INVALID", invalid + " (" + ex.GetType().Name + ")", null);
                await _next(context);
                return;
            }
            var id = Guid.Parse(principal.FindFirst("sub").Value);
            RequestTimingMiddleware.Mark(context, RequestTimingMiddleware.Phase.AvatarLookup);
            var session = await CheckSessionAsync(principal, id);
            if (session.Avatar == null)
            {
                LogRefused(context, session.Code, session.Message, id);
                if (session.RejectStatus != 0)
                {
                    await Reject(context, session.RejectStatus, session.Code, session.Message);
                    return;
                }
                // Bearer-only filters refuse the unauthenticated request. Signed offline-grant
                // exchange retains its separately specified endpoint authentication policy.
                context.Items[AuthenticationErrorItemKey] = session.Message;
                await _next(context);
                return;
            }
            var avatar = new OASISResult<IAvatar>(session.Avatar);
            context.User = principal;
            context.Items[ValidatedPrincipalKey] = principal;
            context.Items["Avatar"] = avatar.Result;
            OASISRequestContext.CurrentAvatarId = id;
            OASISRequestContext.CurrentAvatar = avatar.Result;
            OASISRequestContext.PaidPlanCheck = async () => await Services.Subscription.NftMintPermission.CheckAsync(context) switch
            {
                // The manager applies the paid-plan switch itself, so a plan that is not switched on yet is still a paid plan.
                Services.Subscription.NftMintPermission.Outcome.Allowed or Services.Subscription.NftMintPermission.Outcome.NotYetAvailable => true,
                Services.Subscription.NftMintPermission.Outcome.PlanUnavailable or Services.Subscription.NftMintPermission.Outcome.FoundersUnverified => null,
                _ => false
            };
            // The avatar's saved HyperDrive settings override the DNA defaults for its own requests only.
            var routing = NextGenSoftware.OASIS.API.Core.Configuration.AvatarHyperDriveSettings.FromAvatar(avatar.Result);
            if (routing.IsError)
            { LogRefused(context, routing.ErrorCode, routing.Message, id); await Reject(context, 409, routing.ErrorCode, routing.Message); return; }
            OASISRequestContext.AvatarRoutingOverrides = routing.Result;
            RequestTimingMiddleware.Mark(context, RequestTimingMiddleware.Phase.Endpoint);
            await _next(context);
        }

        /// <summary>
        /// Whether the sign-in session a validated token belongs to is still live, decided exactly as for every bearer
        /// request (<see cref="CheckSessionAsync"/>). The messaging socket asks this again while it stays open, so ending the
        /// session (sign-out, ending all sessions, a password reset) also ends the socket.
        /// </summary>
        public static async Task<bool> SessionStillActiveAsync(ClaimsPrincipal principal, Guid avatarId, System.Threading.CancellationToken cancellation)
        {
            if (principal == null || avatarId == Guid.Empty) return false;
            cancellation.ThrowIfCancellationRequested();
            return (await CheckSessionAsync(principal, avatarId)).Avatar != null;
        }

        /// <summary>The avatar a token's session resolves to, or why not: RejectStatus 0 continues unauthenticated, otherwise the request is refused with it.</summary>
        private readonly record struct SessionCheck(IAvatar Avatar, int RejectStatus, string Code, string Message);

        // The configured HyperDrive mode selects the token protocol. V2 issues and requires session-bound
        // tokens; Legacy (V1) issues unbound tokens that identify the avatar by `sub`. This is a mode
        // switch, never a try-one-then-the-other.
        private static async Task<SessionCheck> CheckSessionAsync(ClaimsPrincipal principal, Guid id)
        {
            if (OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.HyperDriveMode == HyperDriveModes.V2)
            {
                if (!AvatarSessionIdentity.TryReadBinding(principal, out var sessionId, out var authority))
                    return new SessionCheck(null, 0, "TOKEN_NOT_SESSION_BOUND", "The access token has no valid session binding.");
                var bound = await Program.AvatarManager.LoadAvatarForAccessSessionAsync(id, sessionId, authority);
                if (!bound.IsError) return new SessionCheck(bound.Result, 0, null, null);
                return bound.ErrorCode == "ACCESS_SESSION_AUTHORITY_UNAVAILABLE" || bound.ErrorCode == "ACCESS_SESSION_MODE_UNSUPPORTED"
                    ? new SessionCheck(null, 503, bound.ErrorCode, bound.Message)
                    : new SessionCheck(null, 0, bound.ErrorCode ?? "ACCESS_SESSION_REFUSED", bound.Message);
            }
            var avatar = await Program.AvatarManager.LoadAvatarAsync(id);
            if (avatar.IsError)
                return new SessionCheck(null, 503, "AVATAR_LOOKUP_UNAVAILABLE", "The avatar record could not be read.");
            var loaded = avatar.Result;
            if (loaded == null || loaded.Id != id || !loaded.IsActive || loaded.DeletedDate != DateTime.MinValue)
                return new SessionCheck(null, 0, "AVATAR_NOT_ACTIVE", "The avatar is missing, inactive or deleted.");
            // A Legacy token has no session to revoke, so a password reset or global sign-out ends it through the
            // avatar's revocation cutoff: a token issued before the cutoff is refused like an unbound V2 token.
            if (NextGenSoftware.OASIS.API.Core.Managers.AvatarManager.AccessTokenIssuedBeforeRevocation(loaded, ReadIssuedAt(principal)))
                return new SessionCheck(null, 0, "TOKEN_REVOKED", "The access token was issued before the avatar's sessions were ended.");
            // Same request identity as the session-bound path: no credentials, no issued token.
            var hidden = Program.AvatarManager.HideAuthDetails(loaded, true, true, true, true);
            hidden.JwtToken = null;
            return new SessionCheck(hidden, 0, null, null);
        }

        // The token's single issue time (`iat`, whole seconds since the Unix epoch), or null when it is missing or invalid.
        private static DateTime? ReadIssuedAt(ClaimsPrincipal principal)
        {
            var claims = principal.FindAll(JwtRegisteredClaimNames.Iat).ToArray();
            if (claims.Length != 1 || !long.TryParse(claims[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ||
                seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
                return null;
            return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
        }

        // One line per refusal: a stable reason code, the message, the path and the avatar id when known.
        // Never the token, the Authorization header or claim values.
        private void LogRefused(HttpContext context, string reason, string message, Guid? avatarId) =>
            _logger.LogInformation("Bearer refused: reason={Reason} message={Message} path={Path} avatar={AvatarId}",
                reason, message, context.Request.Path.Value, avatarId?.ToString() ?? "unknown");

        private static Task Reject(HttpContext context, int status, string code, string message)
        {
            context.Response.StatusCode = status;
            return context.Response.WriteAsJsonAsync(new { IsError = true, Code = code, Message = message }, context.RequestAborted);
        }
    }
}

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
            // The configured HyperDrive mode selects the token protocol. V2 issues and requires session-bound
            // tokens; Legacy (V1) issues unbound tokens that identify the avatar by `sub`. This is a mode
            // switch, never a try-one-then-the-other.
            var sessionBound = OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.HyperDriveMode == HyperDriveModes.V2;
            OASISResult<IAvatar> avatar;
            RequestTimingMiddleware.Mark(context, RequestTimingMiddleware.Phase.AvatarLookup);
            if (sessionBound)
            {
                if (!AvatarSessionIdentity.TryReadBinding(principal, out var sessionId, out var authority))
                {
                    const string unbound = "The access token has no valid session binding.";
                    context.Items[AuthenticationErrorItemKey] = unbound;
                    LogRefused(context, "TOKEN_NOT_SESSION_BOUND", unbound, id);
                    await _next(context);
                    return;
                }
                avatar = await Program.AvatarManager.LoadAvatarForAccessSessionAsync(id, sessionId, authority);
                if (avatar.IsError)
                {
                    if (avatar.ErrorCode == "ACCESS_SESSION_AUTHORITY_UNAVAILABLE" || avatar.ErrorCode == "ACCESS_SESSION_MODE_UNSUPPORTED")
                    {
                        LogRefused(context, avatar.ErrorCode, avatar.Message, id);
                        await Reject(context, 503, avatar.ErrorCode, avatar.Message);
                    }
                    else
                    {
                        // Bearer-only filters refuse the unauthenticated request. Signed offline-grant
                        // exchange retains its separately specified endpoint authentication policy.
                        context.Items[AuthenticationErrorItemKey] = avatar.Message;
                        LogRefused(context, avatar.ErrorCode ?? "ACCESS_SESSION_REFUSED", avatar.Message, id);
                        await _next(context);
                    }
                    return;
                }
            }
            else
            {
                avatar = await Program.AvatarManager.LoadAvatarAsync(id);
                if (avatar.IsError)
                {
                    const string unavailable = "The avatar record could not be read.";
                    LogRefused(context, "AVATAR_LOOKUP_UNAVAILABLE", unavailable, id);
                    await Reject(context, 503, "AVATAR_LOOKUP_UNAVAILABLE", unavailable);
                    return;
                }
                var loaded = avatar.Result;
                if (loaded == null || loaded.Id != id || !loaded.IsActive || loaded.DeletedDate != DateTime.MinValue)
                {
                    const string inactive = "The avatar is missing, inactive or deleted.";
                    context.Items[AuthenticationErrorItemKey] = inactive;
                    LogRefused(context, "AVATAR_NOT_ACTIVE", inactive, id);
                    await _next(context);
                    return;
                }
                // A Legacy token has no session to revoke, so a password reset or global sign-out ends it through the
                // avatar's revocation cutoff: a token issued before the cutoff is refused like an unbound V2 token.
                if (NextGenSoftware.OASIS.API.Core.Managers.AvatarManager.AccessTokenIssuedBeforeRevocation(loaded, ReadIssuedAt(principal)))
                {
                    const string revoked = "The access token was issued before the avatar's sessions were ended.";
                    context.Items[AuthenticationErrorItemKey] = revoked;
                    LogRefused(context, "TOKEN_REVOKED", revoked, id);
                    await _next(context);
                    return;
                }
                // Same request identity as the session-bound path: no credentials, no issued token.
                avatar.Result = Program.AvatarManager.HideAuthDetails(loaded, true, true, true, true);
                avatar.Result.JwtToken = null;
            }
            context.User = principal;
            context.Items[ValidatedPrincipalKey] = principal;
            context.Items["Avatar"] = avatar.Result;
            OASISRequestContext.CurrentAvatarId = id;
            OASISRequestContext.CurrentAvatar = avatar.Result;
            // The avatar's saved HyperDrive settings override the DNA defaults for its own requests only.
            var routing = NextGenSoftware.OASIS.API.Core.Configuration.AvatarHyperDriveSettings.FromAvatar(avatar.Result);
            if (routing.IsError)
            { LogRefused(context, routing.ErrorCode, routing.Message, id); await Reject(context, 409, routing.ErrorCode, routing.Message); return; }
            OASISRequestContext.AvatarRoutingOverrides = routing.Result;
            RequestTimingMiddleware.Mark(context, RequestTimingMiddleware.Phase.Endpoint);
            await _next(context);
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

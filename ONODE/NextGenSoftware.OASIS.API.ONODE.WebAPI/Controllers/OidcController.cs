using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>
    /// OAuth 2.0 / OpenID Connect provider endpoints — enables HerzID white-label SSO.
    /// All endpoints are disabled unless OASISDNA.OASIS.Security.Oidc.Enabled = true.
    /// </summary>
    [ApiController]
    public class OidcController : OASISControllerBase
    {
        private AvatarManager AvatarManager => Program.AvatarManager;

        /// <summary>The authorisation codes this instance has issued.</summary>
        internal static OidcAuthorizationCodeStore CodeStore { get; set; } = OidcAuthorizationCodeStore.Shared;

        private bool OidcEnabled =>
            OASISDNAManager.OASISDNA?.OASIS?.Security?.Oidc?.Enabled == true;

        private static OidcSettings Oidc => OASISDNAManager.OASISDNA?.OASIS?.Security?.Oidc;

        /// <summary>The issuer: OASIS.Security.Oidc.Issuer only, never the request's Host (the client or a proxy sets it, through
        /// X-Forwarded-Host too). Endpoints check <see cref="ConfigurationProblem"/> first, so it is set when used.</summary>
        private static string Issuer => OidcIssuer.Resolve(Oidc);

        /// <summary>A configuration error (500, server_error) when OIDC is enabled but cannot serve: no usable issuer, or no RSA
        /// key that can sign now. Nothing is guessed, generated or signed with the shared secret instead. Null when ready.</summary>
        private IActionResult ConfigurationProblem()
        {
            var problem = OidcSigningKeys.ConfigurationError(Oidc, DateTime.UtcNow);
            return problem == null ? null : StatusCode(StatusCodes.Status500InternalServerError,
                new { error = "server_error", error_description = "OIDC is enabled on this OASIS instance but is not configured. " + problem });
        }

        // ── Discovery document ────────────────────────────────────────────────

        [HttpGet(".well-known/openid-configuration")]
        [AllowAnonymous]
        public IActionResult Discovery()
        {
            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });
            if (ConfigurationProblem() is { } problem)
                return problem;

            var issuer = Issuer;
            var doc = new
            {
                issuer,
                authorization_endpoint         = $"{issuer}/oauth/authorize",
                token_endpoint                 = $"{issuer}/oauth/token",
                userinfo_endpoint              = $"{issuer}/oauth/userinfo",
                jwks_uri                       = $"{issuer}/oauth/jwks",
                response_types_supported       = new[] { "code" },
                subject_types_supported        = new[] { "public" },
                id_token_signing_alg_values_supported = new[] { OidcSigningKeys.Algorithm },
                scopes_supported               = OidcScopes.Supported,
                token_endpoint_auth_methods_supported = new[] { "client_secret_post", "client_secret_basic", "none" },
                code_challenge_methods_supported = new[] { "S256" },
                claims_supported               = new[] { "sub", "iss", "aud", "azp", "exp", "iat", "auth_time", "nonce", "id", "name", "did", "email",
                                                         "herzid", "herzid_clearance", "herzid_country", "herzid_seq" },
                grant_types_supported          = new[] { "authorization_code", "refresh_token" },
            };

            return Ok(doc);
        }

        // ── JWKS (key set) ────────────────────────────────────────────────────

        [HttpGet("oauth/jwks")]
        [AllowAnonymous]
        public IActionResult Jwks()
        {
            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });

            if (ConfigurationProblem() is { } problem)
                return problem;

            // The public parts of the RS256 signing keys (kty, use, alg, kid, n, e): every key not yet retired, so a client can
            // verify ID tokens, including during a rotation. Clients may cache it for an hour.
            Response.Headers.CacheControl = "public, max-age=3600";
            return Ok(OidcSigningKeys.KeySet(Oidc, DateTime.UtcNow));
        }

        // ── UserInfo ──────────────────────────────────────────────────────────

        /// <summary>
        /// The avatar's claims for the scopes granted. It accepts the access token a client got from /oauth/token: the userinfo
        /// access token (a grant without the full-access scope), checked here and against the WEB4 session it belongs to, or a full
        /// WEB4 session token issued to a client with the full-access scope. Either way only the claims of the granted scopes are
        /// returned, and the openid scope is required. An avatar's own WEB4 session token (no client) gets every claim.
        /// </summary>
        [HttpGet("oauth/userinfo")]
        [AllowAnonymous]
        public async Task<IActionResult> UserInfo()
        {
            Response.Headers.CacheControl = "no-store";
            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });

            if (ConfigurationProblem() is { } problem)
                return problem;

            var (avatar, scope, status) = await UserInfoCallerAsync();
            if (status == StatusCodes.Status503ServiceUnavailable)
                return StatusCode(status, new { error = "temporarily_unavailable" });
            if (avatar == null)
            {
                Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
                return Unauthorized(new { error = "invalid_token" });
            }
            if (scope != null && !OidcScopes.Has(scope, OidcScopes.OpenId))
            {
                Response.Headers.WWWAuthenticate = "Bearer error=\"insufficient_scope\", scope=\"openid\"";
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "insufficient_scope" });
            }

            return Ok(UserInfoClaims(avatar, scope));
        }

        /// <summary>The avatar the userinfo request is for and the scope granted (null for the avatar's own WEB4 session, which sees
        /// every claim); a null avatar when the token is not accepted, with 503 when the session store could not be read.</summary>
        private async Task<(IAvatar Avatar, string Scope, int Status)> UserInfoCallerAsync()
        {
            // A WEB4 session token was accepted by the bearer middleware: the avatar's own (no client), or a client's full-access token.
            var signedIn = Avatar;
            if (signedIn != null)
            {
                var user = HttpContext.User;
                return user?.FindFirst(JwtRegisteredClaimNames.Azp) == null
                    ? (signedIn, null, StatusCodes.Status200OK)
                    : (signedIn, user.FindFirst(OidcAccessTokens.ScopeClaim)?.Value ?? "", StatusCodes.Status200OK);
            }

            var authorization = Request.Headers.Authorization.ToString();
            if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return (null, null, StatusCodes.Status401Unauthorized);
            System.Security.Claims.ClaimsIdentity token;
            try
            {
                token = await OidcAccessTokens.ValidateAsync(authorization.Substring(7).Trim(), Issuer, OidcSigningKeys.Published(Oidc, DateTime.UtcNow));
            }
            catch (Exception ex) when (ex is Microsoft.IdentityModel.Tokens.SecurityTokenException or ArgumentException or InvalidOperationException)
            {
                return (null, null, StatusCodes.Status401Unauthorized);
            }
            if (!Guid.TryParseExact(token.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, "D", out var avatarId) || avatarId == Guid.Empty)
                return (null, null, StatusCodes.Status401Unauthorized);
            var scope = token.FindFirst(OidcAccessTokens.ScopeClaim)?.Value ?? "";

            // The token belongs to a WEB4 session (HyperDrive V2): it ends when that session is revoked or rotated.
            var sessionId = token.FindFirst(AvatarSessionIdentity.SessionClaim)?.Value;
            if (sessionId != null)
            {
                if (!Enum.TryParse<ProviderType>(token.FindFirst(AvatarSessionIdentity.ProviderClaim)?.Value, out var authority))
                    return (null, null, StatusCodes.Status401Unauthorized);
                var session = await AvatarManager.LoadAvatarForAccessSessionAsync(avatarId, sessionId, authority);
                if (session.IsError)
                    return (null, null, session.ErrorCode is "ACCESS_SESSION_AUTHORITY_UNAVAILABLE" or "ACCESS_SESSION_MODE_UNSUPPORTED"
                        ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status401Unauthorized);
                return (session.Result, scope, StatusCodes.Status200OK);
            }

            // HyperDrive V1 sessions carry no binding: the token lives until it expires, like the WEB4 token of that mode.
            var loaded = await AvatarManager.LoadAvatarAsync(avatarId);
            var avatar = loaded?.Result;
            if (loaded == null || loaded.IsError || avatar == null || !avatar.IsActive || avatar.DeletedDate != DateTime.MinValue)
                return (null, null, StatusCodes.Status401Unauthorized);
            return (avatar, scope, StatusCodes.Status200OK);
        }

        /// <summary>The claims userinfo returns: sub and id always; name and did for profile; email for email; the HerzID claims
        /// for herzid. A null scope (the avatar's own WEB4 session) returns every claim.</summary>
        private static Dictionary<string, object> UserInfoClaims(IAvatar avatar, string scope)
        {
            bool Granted(string wanted) => scope == null || OidcScopes.Has(scope, wanted);
            var claims = new Dictionary<string, object>
            {
                ["sub"] = avatar.Id.ToString(),
                ["id"]  = avatar.Id.ToString(),
            };
            if (Granted(OidcScopes.Profile))
            {
                claims["name"] = avatar.FullName ?? "";
                if (!string.IsNullOrEmpty(avatar.DID))
                    claims["did"] = avatar.DID;
            }
            if (Granted(OidcScopes.Email))
                claims["email"] = avatar.Email ?? "";
            if (Granted(OidcScopes.HerzId) && !string.IsNullOrEmpty(avatar.HerzId))
            {
                claims["herzid"]           = avatar.HerzId;
                claims["herzid_clearance"] = avatar.HerzClearanceLevel;
                claims["herzid_country"]   = avatar.HerzCountryCode ?? "";
                claims["herzid_seq"]       = avatar.HerzSequentialNumber;
            }
            return claims;
        }

        // ── Authorize (redirect) ──────────────────────────────────────────────

        /// <summary>
        /// OAuth 2.0 authorization endpoint. Serves only registered clients (OASIS.Security.Oidc.Clients) and redirects only to a
        /// redirect URI registered for the client, matched exactly; a request for another client or redirect URI gets a 400
        /// error and is never redirected. Once both are known, every other error goes back to that redirect URI with the
        /// state (RFC 6749 4.1.2.1). The caller is an avatar signed in to OASIS (its bearer token); without one the answer is
        /// login_required, because OASIS has no sign-in page of its own. A signed-in caller gets a single-use, short-lived
        /// code bound to the client, the redirect URI and the scope granted: the requested scopes the client is registered for
        /// (Clients[].AllowedScopes); a scope this server does not know, or none the client may have, is refused (invalid_scope).
        /// Every client must use PKCE (S256). Only the avatar's own WEB4 session token is accepted here: a token issued to a client
        /// (it names the client in azp) cannot authorise codes, for that client or any other.
        /// The answer is a 302, except for the OASIS sign-in hub: a request whose Origin is one of OASIS.Security.Oidc.HubOrigins and
        /// whose Accept header prefers application/json gets the same redirect URL as JSON ({ redirect_url }). Only the hub origins get
        /// CORS headers here (the OidcHub policy, chosen by this endpoint whatever the case or trailing slash of the path).
        /// </summary>
        [HttpGet("oauth/authorize")]
        [AllowAnonymous]
        [EnableCors(OidcHubOrigins.CorsPolicyName)]
        public IActionResult Authorize(
            [FromQuery] string response_type,
            [FromQuery] string client_id,
            [FromQuery] string redirect_uri,
            [FromQuery] string scope,
            [FromQuery] string state,
            [FromQuery] string code_challenge = null,
            [FromQuery] string code_challenge_method = null,
            [FromQuery] string nonce = null)
        {
            var result = AuthorizeCore(response_type, client_id, redirect_uri, scope, state, code_challenge, code_challenge_method, nonce);
            var request = HttpContext?.Request;
            if (request == null)
                return result;

            // The answer depends on the Accept and Origin headers and can carry a code: caches must key on both and keep none of it.
            AddVary(Response, "Accept", "Origin");
            Response.Headers.CacheControl = "no-store";
            if (!IsHubJsonRequest(request))
                return result;

            // JSON mode is for the OASIS sign-in hub, which holds the avatar token and cannot make the browser send it on a redirect.
            // Same checks as the 302 path (it is the same method); only the reply shape differs: the redirect URL (the code and state, or the
            // error and state) as JSON. A 400 for an unknown client or redirect_uri stays a 400 with no URL.
            if (result is RedirectResult redirect)
                return Ok(new { redirect_url = redirect.Url });
            return result;
        }

        /// <summary>
        /// What the OASIS sign-in hub shows the avatar before it approves a sign-in: the client's name, the origin of the redirect
        /// URI and the scopes the client would be granted. The checks are those of <see cref="Authorize"/> (a registered client, a
        /// redirect URI registered for it exactly, a scope it may be granted, the avatar's own WEB4 session token), and no code is
        /// issued. Every error is JSON with the authorize error code: 400 unauthorized_client, invalid_request or invalid_scope, and
        /// 401 login_required. Only the hub origins get CORS headers here, as on /oauth/authorize.
        /// </summary>
        [HttpGet("oauth/authorize/client")]
        [AllowAnonymous]
        [EnableCors(OidcHubOrigins.CorsPolicyName)]
        public IActionResult AuthorizeClient([FromQuery] string client_id, [FromQuery] string redirect_uri, [FromQuery] string scope)
        {
            if (HttpContext?.Request != null)
            {
                AddVary(Response, "Origin");
                Response.Headers.CacheControl = "no-store";
            }
            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });
            if (ConfigurationProblem() is { } problem)
                return problem;

            var client = OidcClientRegistry.Find(Oidc, client_id);
            if (client == null)
                return BadRequest(new { error = "unauthorized_client", error_description = "The client is not registered." });
            if (!OidcClientRegistry.IsRegisteredRedirectUri(client, redirect_uri))
                return BadRequest(new { error = "invalid_request", error_description = "redirect_uri is not registered for this client." });

            var (granted, scopeError, scopeDescription) = OidcScopes.Grant(client, scope);
            if (scopeError != null)
                return BadRequest(new { error = scopeError, error_description = scopeDescription });

            if (FirstPartyAvatar == null)
                return Unauthorized(new { error = "login_required", error_description = "Sign the avatar in to OASIS and send its own access token (not one issued to a client) with this request." });

            return Ok(new
            {
                client_id = client.ClientId,
                client_name = string.IsNullOrWhiteSpace(client.Name) ? client.ClientId : client.Name,
                redirect_origin = RedirectOrigin(redirect_uri),
                scopes = granted,
            });
        }

        /// <summary>Where a registered redirect URI sends the browser, as the hub shows it: scheme://host[:port] for a web address, or
        /// the app's scheme (com.example.app:) for a native app.</summary>
        private static string RedirectOrigin(string redirectUri)
        {
            var uri = new Uri(redirectUri, UriKind.Absolute);
            return string.IsNullOrEmpty(uri.Authority) ? uri.Scheme + ":" : uri.GetLeftPart(UriPartial.Authority);
        }

        /// <summary>True only for the OASIS sign-in hub asking for JSON: its Origin is exactly one of the hub origins and its parsed
        /// Accept header prefers application/json. Any other request (a client's own origin, a server, a browser navigation, an SDK
        /// that always sends application/json) gets the normal 302.</summary>
        private static bool IsHubJsonRequest(HttpRequest request)
            => OidcHubOrigins.IsHubOrigin(OASISDNAManager.OASISDNA?.OASIS?.Security?.Oidc, request.Headers.Origin) &&
               OidcHubOrigins.PrefersJson(request.Headers.Accept);

        /// <summary>Adds each header name to Vary unless it is already there.</summary>
        private static void AddVary(HttpResponse response, params string[] names)
        {
            var present = response.Headers.Vary.ToString().Split(',').Select(name => name.Trim()).ToList();
            foreach (var name in names)
                if (!present.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    response.Headers.AppendCommaSeparatedValues("Vary", name);
                    present.Add(name);
                }
        }

        /// <summary>The authorisation checks and the redirect they end in; <see cref="Authorize"/> only changes the reply shape.</summary>
        [NonAction]
        private IActionResult AuthorizeCore(
            [FromQuery] string response_type,
            [FromQuery] string client_id,
            [FromQuery] string redirect_uri,
            [FromQuery] string scope,
            [FromQuery] string state,
            [FromQuery] string code_challenge = null,
            [FromQuery] string code_challenge_method = null,
            [FromQuery] string nonce = null)
        {
            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });
            if (ConfigurationProblem() is { } problem)
                return problem;

            var oidc = Oidc;

            // Only a registered client, and only a redirect URI registered for it (exact match), is ever answered by a redirect.
            // Anything else gets an error here, so this endpoint can never send a browser to an address the caller chose.
            var client = OidcClientRegistry.Find(oidc, client_id);
            if (client == null)
                return BadRequest(new { error = "unauthorized_client", error_description = "The client is not registered." });
            if (!OidcClientRegistry.IsRegisteredRedirectUri(client, redirect_uri))
                return BadRequest(new { error = "invalid_request", error_description = "redirect_uri is not registered for this client." });

            // From here the client and its redirect URI are known, so every error goes back to that URI with the state.
            if (response_type != "code")
                return ErrorRedirect(redirect_uri, state, "unsupported_response_type", "Only response_type=code is supported.");

            // PKCE with S256, for every client: a confidential client's secret proves who exchanges the code, not that it is the
            // party that started this sign-in (RFC 9700 2.1.1).
            if (code_challenge_method != "S256" || !OidcAuthorizationCodeStore.IsChallenge(code_challenge))
                return ErrorRedirect(redirect_uri, state, "invalid_request", "Every client must use PKCE: code_challenge (43 base64url characters, the S256 hash of the verifier) with code_challenge_method=S256.");

            var (granted, scopeError, scopeDescription) = OidcScopes.Grant(client, scope);
            if (scopeError != null)
                return ErrorRedirect(redirect_uri, state, scopeError, scopeDescription);

            if (nonce != null && (nonce.Length == 0 || nonce.Length > 256))
                return ErrorRedirect(redirect_uri, state, "invalid_request", "nonce must be 1 to 256 characters.");

            var avatar = FirstPartyAvatar;
            if (avatar == null)
                return ErrorRedirect(redirect_uri, state, "login_required", "Sign the avatar in to OASIS and send its own access token (not one issued to a client) with this request.");

            var lifetime = oidc?.AuthorizationCodeLifetimeSeconds > 0 ? oidc.AuthorizationCodeLifetimeSeconds : 60;
            var code = CodeStore.Issue(avatar.Id, client.ClientId, redirect_uri, code_challenge, lifetime, OidcScopes.Join(granted), nonce,
                // When the person signed in to the session approving this, not the time of the approval.
                long.TryParse(User.FindFirst("auth_time")?.Value, out long signedIn) ? DateTimeOffset.FromUnixTimeSeconds(signedIn).UtcDateTime : (DateTime?)null);
            var location = QueryHelpers.AddQueryString(redirect_uri, "code", code);
            if (!string.IsNullOrEmpty(state))
                location = QueryHelpers.AddQueryString(location, "state", state);
            return Redirect(location);
        }

        // ── Token endpoint ────────────────────────────────────────────────────

        /// <summary>
        /// OAuth 2.0 token endpoint.  Accepts authorization_code and refresh_token grant types, for a registered client that
        /// authenticates (secret for a confidential client). A code is exchanged once, for the client and redirect URI it was
        /// issued to and with its PKCE verifier, and starts a new WEB4 session for the avatar. The access token is the session's
        /// WEB4 token only when the grant includes the full-access scope (oasis_api); otherwise it is a token only /oauth/userinfo
        /// accepts. Either way it names the client (azp) and the scope. The refresh token is sealed by this server: it works only
        /// for the client it was issued to, keeps the granted scope (a refresh may narrow it, never widen it), and is not a WEB4
        /// refresh token.
        /// </summary>
        [HttpPost("oauth/token")]
        [AllowAnonymous]
        [Consumes("application/x-www-form-urlencoded")]
        public async Task<IActionResult> Token([FromForm] OidcTokenRequest form)
        {
            // Token responses carry credentials, so no cache may keep one, error or not (RFC 6749 5.1 and 5.2).
            Response.Headers.CacheControl = "no-store";
            Response.Headers.Pragma = "no-cache";

            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });
            if (ConfigurationProblem() is { } problem)
                return problem;

            var security = OASISDNAManager.OASISDNA?.OASIS?.Security;

            // The client authenticates first, on every grant: a registered client, and its secret when it has one.
            var client = AuthenticateClient(security?.Oidc, form);
            if (client == null)
            {
                Response.Headers["WWW-Authenticate"] = "Basic realm=\"oauth\"";
                return StatusCode(StatusCodes.Status401Unauthorized, new { error = "invalid_client" });
            }

            var ip = NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext) ?? "unknown";

            if (form.grant_type == "authorization_code")
            {
                // The code is taken (and so spent) once; it must have been issued to this client for this redirect_uri. A code
                // with a challenge needs its verifier, and a public client's code always does: it has no secret to prove itself.
                var grant = CodeStore.TryTake(form.code);
                if (grant == null ||
                    !string.Equals(grant.ClientId, client.ClientId, StringComparison.Ordinal) ||
                    !string.Equals(grant.RedirectUri, form.redirect_uri ?? "", StringComparison.Ordinal) ||
                    !OidcAuthorizationCodeStore.VerifierMatches(grant.CodeChallenge, form.code_verifier))
                    return BadRequest(new { error = "invalid_grant" });

                // The scope granted, less any scope the client's registration no longer allows.
                var scope = OidcScopes.StillAllowed(client, grant.Scope);
                if (scope.Count == 0)
                    return BadRequest(new { error = "invalid_grant", error_description = "The client is no longer allowed the scope granted." });

                // A new session for the avatar: a new refresh token whose hash is stored. The stored credentials are never returned.
                var scopeText = OidcScopes.Join(scope);
                var session = await AvatarManager.IssueSessionAsync(grant.AvatarId, ip, client.ClientId, scopeText,
                    grant.SignedInUtc);
                if (session.IsError || !IsSession(session.Result))
                    return BadRequest(new { error = "invalid_grant", error_description = "A session could not be started for the avatar." });

                return Ok(TokenResponse(client, session.Result, scopeText, scopeText, grant));
            }

            if (form.grant_type == "refresh_token")
            {
                if (string.IsNullOrEmpty(form.refresh_token))
                    return BadRequest(new { error = "invalid_request", error_description = "refresh_token required." });

                // Only a refresh token this server sealed for this client is accepted: not another client's, and not a WEB4 one.
                var sealedGrant = OidcRefreshTokens.Unprotect(form.refresh_token, security?.SecretKey);
                if (sealedGrant == null || !string.Equals(sealedGrant.ClientId, client.ClientId, StringComparison.Ordinal))
                    return BadRequest(new { error = "invalid_grant" });
                var granted = OidcScopes.StillAllowed(client, sealedGrant.Scope);
                if (granted.Count == 0)
                    return BadRequest(new { error = "invalid_grant", error_description = "The client is no longer allowed the scope granted." });

                // A refresh may ask for less than was granted (RFC 6749 6), never more; without scope it gets the whole grant.
                var scope = granted;
                if (form.scope != null)
                {
                    var requested = OidcScopes.Parse(form.scope);
                    if (requested == null || requested.Count == 0 || requested.Any(s => !granted.Contains(s, StringComparer.Ordinal)))
                        return BadRequest(new { error = "invalid_scope", error_description = "A refresh can only ask for scopes that were granted." });
                    scope = requested;
                }

                // The session is rotated: it gets a new refresh credential and a new access token for it.
                var scopeText = OidcScopes.Join(scope);
                var refreshResult = AvatarManager.RefreshToken(sealedGrant.SessionRefreshToken, ip, client.ClientId, scopeText);
                if (refreshResult.IsError || !IsSession(refreshResult.Result))
                    return BadRequest(new { error = "invalid_grant" });

                // The new refresh token keeps the whole grant, so a narrowed refresh does not shrink later ones.
                return Ok(TokenResponse(client, refreshResult.Result, scopeText, OidcScopes.Join(granted)));
            }

            return BadRequest(new { error = "unsupported_grant_type" });
        }

        /// <summary>The registered client the request is from, or null: its id (form, or HTTP Basic) must be registered, and a
        /// confidential client must present its secret.</summary>
        private OidcClientSettings AuthenticateClient(OidcSettings oidc, OidcTokenRequest form)
        {
            string clientId = form?.client_id, secret = form?.client_secret;
            string authorization = Request.Headers.Authorization.ToString();
            if (authorization.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var pair = Encoding.UTF8.GetString(Convert.FromBase64String(authorization.Substring(6).Trim()));
                    int colon = pair.IndexOf(':');
                    if (colon < 0) return null;
                    string basicId = Uri.UnescapeDataString(pair.Substring(0, colon)), basicSecret = Uri.UnescapeDataString(pair.Substring(colon + 1));
                    if (!string.IsNullOrEmpty(clientId) && clientId != basicId) return null;
                    clientId = basicId;
                    secret = basicSecret;
                }
                catch (FormatException) { return null; }
            }

            var client = OidcClientRegistry.Find(oidc, clientId);
            if (client == null)
                return null;
            if (OidcClientRegistry.IsConfidential(client) && !OidcClientRegistry.SecretMatches(client, secret))
                return null;
            return client;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        /// <summary>The signed-in avatar when the request carries the avatar's own WEB4 session token; null when it carries none or
        /// a token issued to a client (one that names the client in azp).</summary>
        private IAvatar FirstPartyAvatar
            => HttpContext?.User?.FindFirst(JwtRegisteredClaimNames.Azp) == null ? Avatar : null;

        /// <summary>An error for a known client, sent to its registered redirect URI with the state (RFC 6749 4.1.2.1).</summary>
        private RedirectResult ErrorRedirect(string redirectUri, string state, string error, string description)
        {
            var location = QueryHelpers.AddQueryString(redirectUri, "error", error);
            location = QueryHelpers.AddQueryString(location, "error_description", description);
            if (!string.IsNullOrEmpty(state))
                location = QueryHelpers.AddQueryString(location, "state", state);
            return Redirect(location);
        }

        /// <summary>True for a sign-in or refresh response from the AvatarManager: it holds the session's access token and its
        /// new refresh token.</summary>
        private static bool IsSession(IAvatar session)
            => session != null && !string.IsNullOrEmpty(session.JwtToken) && !string.IsNullOrEmpty(session.RefreshToken);

        /// <summary>
        /// The token response for a session issued to <paramref name="client"/> for <paramref name="scope"/>. With the full-access
        /// scope the access token is the session's own WEB4 token from the AvatarManager (it names the client and scope); otherwise
        /// it is a userinfo access token bound to the same session and expiring with it. The refresh token seals the session's
        /// refresh credential with the client and <paramref name="grantedScope"/>, so only this server can read it.
        /// </summary>
        private object TokenResponse(OidcClientSettings client, IAvatar session, string scope, string grantedScope, OidcAuthorizationGrant code = null)
        {
            var secretKey = OASISDNAManager.OASISDNA?.OASIS?.Security?.SecretKey;
            var signer = OidcSigningKeys.Signer(Oidc, DateTime.UtcNow);
            var web4Token = new JwtSecurityTokenHandler().ReadJwtToken(session.JwtToken);
            var expires = web4Token.ValidTo;
            var accessToken = OidcScopes.Has(scope, OidcScopes.FullAccess)
                ? session.JwtToken
                : OidcAccessTokens.Issue(Issuer, session.Id, client.ClientId, scope,
                    web4Token.Claims.FirstOrDefault(c => c.Type == AvatarSessionIdentity.SessionClaim)?.Value,
                    web4Token.Claims.FirstOrDefault(c => c.Type == AvatarSessionIdentity.ProviderClaim)?.Value,
                    expires, signer);
            var response = new Dictionary<string, object>
            {
                ["access_token"]  = accessToken,
                ["token_type"]    = "Bearer",
                ["expires_in"]    = Math.Max(0, (int)(expires - DateTime.UtcNow).TotalSeconds),
                ["refresh_token"] = OidcRefreshTokens.Protect(new OidcRefreshGrant(client.ClientId, grantedScope, session.RefreshToken), secretKey),
                ["scope"]         = scope,
            };
            // An ID token for a code granted openid (OpenID Connect Core 3.1.3.3); the refresh grant returns none.
            if (code != null && OidcScopes.Has(scope, OidcScopes.OpenId))
                response["id_token"] = OidcIdTokens.Issue(Issuer, session.Id, client.ClientId, code.AuthTimeUtc, code.Nonce, expires, signer);
            return response;
        }
    }

}

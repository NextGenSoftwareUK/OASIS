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

        private string ResolveIssuer()
        {
            var configured = OASISDNAManager.OASISDNA?.OASIS?.Security?.Oidc?.Issuer;
            if (!string.IsNullOrWhiteSpace(configured))
                return configured.TrimEnd('/');
            var req = HttpContext.Request;
            return $"{req.Scheme}://{req.Host}";
        }

        // ── Discovery document ────────────────────────────────────────────────

        [HttpGet(".well-known/openid-configuration")]
        [AllowAnonymous]
        public IActionResult Discovery()
        {
            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });

            var issuer = ResolveIssuer();
            var doc = new
            {
                issuer,
                authorization_endpoint         = $"{issuer}/oauth/authorize",
                token_endpoint                 = $"{issuer}/oauth/token",
                userinfo_endpoint              = $"{issuer}/oauth/userinfo",
                jwks_uri                       = $"{issuer}/oauth/jwks",
                response_types_supported       = new[] { "code" },
                subject_types_supported        = new[] { "public" },
                id_token_signing_alg_values_supported = new[] { "HS256" },
                scopes_supported               = new[] { "openid", "profile", "email", "herzid" },
                token_endpoint_auth_methods_supported = new[] { "client_secret_post", "client_secret_basic", "none" },
                code_challenge_methods_supported = new[] { "S256" },
                claims_supported               = new[] { "sub", "iss", "name", "email", "id", "did", "herzid", "herzid_clearance" },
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

            // Tokens are signed with the instance's HMAC secret (OASIS.Security.SecretKey). A symmetric key can only be checked by
            // someone who holds it, and whoever holds it can sign tokens, so it never leaves the server: the key set is empty.
            // A client reads the avatar's claims from /oauth/userinfo with its access token.
            return Ok(new { keys = Array.Empty<object>() });
        }

        // ── UserInfo ──────────────────────────────────────────────────────────

        [HttpGet("oauth/userinfo")]
        [Authorize]
        public IActionResult UserInfo()
        {
            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });

            var avatar = Avatar;
            if (avatar == null)
                return Unauthorized(new { error = "invalid_token" });

            var claims = new Dictionary<string, object>
            {
                ["sub"]   = avatar.Id.ToString(),
                ["name"]  = avatar.FullName ?? "",
                ["email"] = avatar.Email ?? "",
                ["id"]    = avatar.Id.ToString(),
            };

            if (!string.IsNullOrEmpty(avatar.DID))
                claims["did"] = avatar.DID;

            if (!string.IsNullOrEmpty(avatar.HerzId))
            {
                claims["herzid"]           = avatar.HerzId;
                claims["herzid_clearance"] = avatar.HerzClearanceLevel;
                claims["herzid_country"]   = avatar.HerzCountryCode ?? "";
                claims["herzid_seq"]       = avatar.HerzSequentialNumber;
            }

            return Ok(claims);
        }

        // ── Authorize (redirect) ──────────────────────────────────────────────

        /// <summary>
        /// OAuth 2.0 authorization endpoint. Serves only registered clients (OASIS.Security.Oidc.Clients) and redirects only to a
        /// redirect URI registered for the client, matched exactly; a request for another client or redirect URI gets a 400
        /// error and is never redirected. Once both are known, every other error goes back to that redirect URI with the
        /// state (RFC 6749 4.1.2.1). The caller is an avatar signed in to OASIS (its bearer token); without one the answer is
        /// login_required, because OASIS has no sign-in page of its own. A signed-in caller gets a single-use, short-lived
        /// code bound to the client and redirect URI. Public clients must use PKCE (S256).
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
            [FromQuery] string code_challenge_method = null)
        {
            var result = AuthorizeCore(response_type, client_id, redirect_uri, scope, state, code_challenge, code_challenge_method);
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
            [FromQuery] string code_challenge_method = null)
        {
            if (!OidcEnabled)
                return NotFound(new { error = "OIDC not enabled on this OASIS instance." });

            var oidc = OASISDNAManager.OASISDNA?.OASIS?.Security?.Oidc;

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

            // PKCE: S256 only. A public client has no secret to prove who it is, so it must use it.
            if (!string.IsNullOrEmpty(code_challenge) || !string.IsNullOrEmpty(code_challenge_method))
            {
                if (code_challenge_method != "S256" || string.IsNullOrEmpty(code_challenge) || code_challenge.Length < 43 || code_challenge.Length > 128)
                    return ErrorRedirect(redirect_uri, state, "invalid_request", "code_challenge must be given with code_challenge_method=S256.");
            }
            else if (!OidcClientRegistry.IsConfidential(client))
                return ErrorRedirect(redirect_uri, state, "invalid_request", "A public client must use PKCE (code_challenge with code_challenge_method=S256).");

            var avatar = Avatar;
            if (avatar == null)
                return ErrorRedirect(redirect_uri, state, "login_required", "Sign the avatar in to OASIS and send its access token with this request.");

            var lifetime = oidc?.AuthorizationCodeLifetimeSeconds > 0 ? oidc.AuthorizationCodeLifetimeSeconds : 60;
            var code = CodeStore.Issue(avatar.Id, client.ClientId, redirect_uri, code_challenge, lifetime);
            var location = QueryHelpers.AddQueryString(redirect_uri, "code", code);
            if (!string.IsNullOrEmpty(state))
                location = QueryHelpers.AddQueryString(location, "state", state);
            return Redirect(location);
        }

        // ── Token endpoint ────────────────────────────────────────────────────

        /// <summary>
        /// OAuth 2.0 token endpoint.  Accepts authorization_code and refresh_token grant types, for a registered client that
        /// authenticates (secret for a confidential client). A code is exchanged once, for the client and redirect URI it was
        /// issued to, and starts a new session: the refresh token returned is a new one, never a stored credential.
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

            var security = OASISDNAManager.OASISDNA?.OASIS?.Security;

            // The client authenticates first, on every grant: a registered client, and its secret when it has one.
            var client = AuthenticateClient(security?.Oidc, form);
            if (client == null)
            {
                Response.Headers["WWW-Authenticate"] = "Basic realm=\"oauth\"";
                return StatusCode(StatusCodes.Status401Unauthorized, new { error = "invalid_client" });
            }

            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

            if (form.grant_type == "authorization_code")
            {
                // The code is taken (and so spent) once; it must have been issued to this client for this redirect_uri. A code
                // with a challenge needs its verifier, and a public client's code always does: it has no secret to prove itself.
                var grant = CodeStore.TryTake(form.code);
                if (grant == null ||
                    !string.Equals(grant.ClientId, client.ClientId, StringComparison.Ordinal) ||
                    !string.Equals(grant.RedirectUri, form.redirect_uri ?? "", StringComparison.Ordinal) ||
                    ((!string.IsNullOrEmpty(grant.CodeChallenge) || !OidcClientRegistry.IsConfidential(client)) &&
                     !OidcAuthorizationCodeStore.VerifierMatches(grant.CodeChallenge, form.code_verifier)))
                    return BadRequest(new { error = "invalid_grant" });

                // A new session for the avatar: a new refresh token whose hash is stored. The stored credentials are never returned.
                var session = await AvatarManager.IssueSessionAsync(grant.AvatarId, ip);
                if (session.IsError || !IsSession(session.Result))
                    return BadRequest(new { error = "invalid_grant", error_description = "A session could not be started for the avatar." });

                return Ok(TokenResponse(session.Result, form.scope));
            }

            if (form.grant_type == "refresh_token")
            {
                if (string.IsNullOrEmpty(form.refresh_token))
                    return BadRequest(new { error = "invalid_request", error_description = "refresh_token required." });

                // The refresh token is rotated: the session gets a new one and a new access token for it.
                var refreshResult = AvatarManager.RefreshToken(form.refresh_token, ip);
                if (refreshResult.IsError || !IsSession(refreshResult.Result))
                    return BadRequest(new { error = "invalid_grant" });

                return Ok(TokenResponse(refreshResult.Result, form.scope));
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

        /// <summary>The token response for a session. The access token is the session's own WEB4 token from the AvatarManager,
        /// bound to the session (so every WEB4 endpoint, userinfo included, accepts it and a revoked session ends it), with
        /// the issuer and lifetime WEB4 checks.</summary>
        private static object TokenResponse(IAvatar session, string scope)
        {
            var expires = new JwtSecurityTokenHandler().ReadJwtToken(session.JwtToken).ValidTo;
            return new
            {
                access_token  = session.JwtToken,
                token_type    = "Bearer",
                expires_in    = Math.Max(0, (int)(expires - DateTime.UtcNow).TotalSeconds),
                refresh_token = session.RefreshToken,
                scope         = scope ?? "openid profile email herzid",
            };
        }
    }

}

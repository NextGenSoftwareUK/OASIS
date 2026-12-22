using System;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>
    /// Sign up / sign in to OASIS with an external identity provider. Flow: POST start (returns the provider URL) -> provider ->
    /// GET/POST callback (validates, then sends the browser back with only a one-time ticket) -> POST redeem (the avatar session, over fetch).
    /// No token is ever put in a URL.
    /// </summary>
    [Route("api/avatar/external")]
    [ApiController]
    public class ExternalAuthController : OASISControllerBase
    {
        public static ExternalAuthStore Store = new ExternalAuthStore();
        public static ExternalProviderClient Client = new ExternalProviderClient();
        private readonly ILogger<ExternalAuthController> _logger;
        public ExternalAuthController(ILogger<ExternalAuthController> logger) { _logger = logger; }

        private static ExternalProvidersSettings Config => OASISDNAManager.OASISDNA?.OASIS?.Security?.ExternalProviders ?? new ExternalProvidersSettings();
        private IExternalAvatarStore Avatars => new ExternalAvatarStore(Program.AvatarManager, _logger);
        /// <summary>Always the configured public URL: the Host header is attacker-influenced and must never decide the redirect_uri.</summary>
        private string PublicBase => (Config.PublicBaseUrl ?? "").TrimEnd('/');
        public static readonly TimeSpan RecentSignIn = TimeSpan.FromMinutes(10);
        private static readonly System.Text.RegularExpressions.Regex Sha256Hex = new("^[0-9a-f]{64}$", System.Text.RegularExpressions.RegexOptions.Compiled);
        private string CallbackUrl(string provider) => $"{PublicBase}/api/avatar/external/{provider}/callback";

        public class StartRequest { public string ReturnUrl { get; set; } public bool Link { get; set; } /** <summary>Lowercase hex SHA-256 of a secret the page keeps (sessionStorage). Only the page holding that secret can redeem the ticket.</summary> */ public string Challenge { get; set; } }
        public class StartResponse { public string AuthorizeUrl { get; set; } public string State { get; set; } }
        public class TicketRequest { public string Ticket { get; set; } public string Verifier { get; set; } /** <summary>Linking by an avatar with MFA on: a current authenticator code (or a recovery code).</summary> */ public string SecondFactorCode { get; set; } public string RecoveryCode { get; set; } }
        public class ExternalResultResponse { public string Status { get; set; } public string Message { get; set; } public string ErrorCode { get; set; } public string Provider { get; set; } public string Email { get; set; } public IAvatar Avatar { get; set; } }

        private void setTokenCookie(string token) => AvatarSessionCookie.Append(HttpContext, token);
        private string ipAddress() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty;   // trusted-proxy aware via the forwarded-headers middleware, never the raw header

        private bool ReturnAllowed(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "https" && !(u.Scheme == "http" && u.IsLoopback))) return false;
            var origin = u.GetLeftPart(UriPartial.Authority);
            return Config.AllowedReturnOrigins?.Any(o => string.Equals(o?.TrimEnd('/'), origin, StringComparison.OrdinalIgnoreCase)) == true;
        }

        /// <summary>The providers that are switched on, for the button row.</summary>
        [HttpGet("providers")]
        public IActionResult Providers()
            => Ok(ExternalProviderCatalog.All.Keys.Where(k => ExternalProviderCatalog.SettingsFor(Config, k)?.Enabled == true).ToArray());

        /// <summary>Starts a flow. With <c>link</c> the caller must be a signed-in avatar and the provider account will be linked to it.</summary>
        [HttpPost("{provider}/start")]
        public IActionResult Start(string provider, [FromBody] StartRequest request)
        {
            if (!ExternalProviderCatalog.All.TryGetValue(provider ?? "", out var def)) return NotFound(new { error = "unknown_provider" });
            var s = ExternalProviderCatalog.SettingsFor(Config, def.Name);
            if (s == null || !s.Enabled || string.IsNullOrWhiteSpace(s.ClientId)) return NotFound(new { error = "provider_disabled" });
            if (request == null || !ReturnAllowed(request.ReturnUrl)) return BadRequest(new { error = "return_url_not_allowed" });
            var challenge0 = (request.Challenge ?? "").ToLowerInvariant();
            if (!Sha256Hex.IsMatch(challenge0)) return BadRequest(new { error = "challenge_required" });
            var link = Guid.Empty;
            if (request.Link)
            {
                if (Avatar == null) return Unauthorized(new { error = "sign_in_required_to_link" });
                link = Avatar.Id;
            }
            if (def.Name == "apple")
            {
                try { AppleClientSecret.ValidateKey(s); }
                catch (Exception ex) { _logger.LogError(ex, "Apple sign-in is disabled: the configured key is unusable"); return StatusCode(503, new { error = "provider_misconfigured" }); }
            }
            var (verifier, challenge) = ExternalProviderClient.NewPkce();
            if (string.IsNullOrWhiteSpace(PublicBase)) return StatusCode(503, new { error = "public_base_url_not_configured" });
            var flow = Store.StartFlow(def.Name, request.ReturnUrl, link, def.UsesPkce ? verifier : null, challenge0, ClientIp());
            if (flow == null) return StatusCode(429, new { error = "too_many_sign_ins_in_progress" });
            return Ok(new StartResponse { AuthorizeUrl = Client.BuildAuthorizeUrl(def, s, CallbackUrl(def.Name), flow, def.UsesPkce ? challenge : null), State = flow.State });
        }

        [HttpGet("{provider}/callback")]
        public Task<IActionResult> CallbackGet(string provider, [FromQuery] string code, [FromQuery] string state, [FromQuery] string error) => Finish(provider, code, state, error);

        /// <summary>Apple posts the result (response_mode=form_post).</summary>
        [HttpPost("{provider}/callback")]
        public Task<IActionResult> CallbackPost(string provider, [FromForm] string code, [FromForm] string state, [FromForm] string error) => Finish(provider, code, state, error);

        private async Task<IActionResult> Finish(string provider, string code, string state, string providerError)
        {
            var flow = Store.TakeFlow(state);
            if (flow == null || !string.Equals(flow.Provider, provider, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { error = "invalid_or_expired_state" });          // no redirect: the return URL is not trusted without a valid flow
            ExternalAuthTicket ticket;
            try
            {
                if (!string.IsNullOrEmpty(providerError) || string.IsNullOrEmpty(code))
                    ticket = Store.IssueFailure(ExternalOutcome.Fail("EXTERNAL_DENIED", "The sign-in was cancelled or refused at the provider."), flow);
                else
                {
                    var def = ExternalProviderCatalog.All[flow.Provider];
                    var identity = await Client.ExchangeAsync(def, ExternalProviderCatalog.SettingsFor(Config, def.Name), code, CallbackUrl(def.Name), flow);
                    ticket = Store.IssueTicket(identity, flow);   // proof only: nothing is signed in or linked until the ticket is redeemed by this browser
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "External sign-in with {Provider} failed", flow.Provider);
                ticket = Store.IssueFailure(ExternalOutcome.Fail("EXTERNAL_FAILED", "The sign-in with the provider could not be completed."), flow);
            }
            // The ticket rides in the fragment: it is never sent to a server, logged, or leaked through Referer.
            var returnUrl = flow.ReturnUrl; var hash = returnUrl.IndexOf('#'); if (hash >= 0) returnUrl = returnUrl.Substring(0, hash);
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers["Cache-Control"] = "no-store";
            return Redirect($"{returnUrl}#external_ticket={ticket.Id}&flow={flow.State}&provider={Uri.EscapeDataString(flow.Provider)}");
        }

        /// <summary>Exchanges the one-time ticket for the result (the avatar session when signed in). Single use, two minutes.</summary>
        [HttpPost("redeem")]
        public async Task<IActionResult> Redeem([FromBody] TicketRequest request)
        {
            // Linking by an avatar with a second factor needs a fresh code. Checked before the ticket is used up, so asking does not burn it.
            var peek = Store.PeekTicket(request?.Ticket);
            if (peek != null && peek.LinkAvatarId != Guid.Empty && Avatar != null && Avatar.Id == peek.LinkAvatarId
                && ExternalAuthStore.HashMatches(peek.ChallengeHash, request.Verifier))
            {
                var mfa = HttpContext.RequestServices?.GetService(typeof(NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Mfa.MfaService)) as NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Mfa.MfaService;
                if (mfa != null && mfa.IsEnabled && (await mfa.StatusAsync(Avatar.Id)).Enabled)
                {
                    if (string.IsNullOrWhiteSpace(request.SecondFactorCode) && string.IsNullOrWhiteSpace(request.RecoveryCode))
                        return StatusCode(403, new { error = "second_factor_required", message = "Enter a code from your authenticator app to link this sign-in method." });
                    if (!await mfa.ConfirmFreshAsync(Avatar.Id, request.SecondFactorCode, request.RecoveryCode))
                        return StatusCode(403, new { error = "second_factor_invalid", message = "That code is not right." });
                }
            }
            // Only the page that started the flow holds the verifier (kept in sessionStorage), so a ticket that lands in any other browser, or is forwarded, cannot be redeemed.
            // A wrong verifier is refused BEFORE the ticket is taken, so someone holding a leaked ticket cannot burn it; the take itself is atomic, so two right-verifier calls still redeem once.
            var known = Store.PeekTicket(request?.Ticket);
            if (known == null) return BadRequest(new { error = "invalid_or_expired_ticket" });
            if (!ExternalAuthStore.HashMatches(known.ChallengeHash, request.Verifier)) return BadRequest(new { error = "verifier_mismatch" });
            var t = Store.TakeTicket(request.Ticket);
            if (t == null) return BadRequest(new { error = "invalid_or_expired_ticket" });
            Response.Headers["Cache-Control"] = "no-store";

            ExternalOutcome o;
            if (t.Failure != null) o = t.Failure;
            else
            {
                if (t.LinkAvatarId != Guid.Empty)
                {
                    // Linking is the account-takeover step: only the avatar that asked, and only on a fresh sign-in.
                    if (Avatar == null || Avatar.Id != t.LinkAvatarId) return Unauthorized(new { error = "sign_in_required_to_link" });
                    if (!SignedInRecently()) return StatusCode(403, new { error = "recent_sign_in_required", message = "Sign in again, then link the account." });
                }
                try { o = await ExternalSignInPolicy.ResolveAsync(t.Identity, t.LinkAvatarId, ipAddress(), Avatars); }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "External sign-in resolution failed");
                    o = ExternalOutcome.Fail("EXTERNAL_FAILED", "The sign-in with the provider could not be completed.");
                }
            }
            if (o.Avatar?.RefreshToken != null) setTokenCookie(o.Avatar.RefreshToken);
            return Ok(new ExternalResultResponse { Status = o.Status, Message = o.Message, ErrorCode = o.ErrorCode, Provider = o.Identity?.Provider, Email = o.Identity?.Email, Avatar = o.Avatar });
        }

        /// <summary>
        /// The client key for the per-client flow cap: the connection's remote address, which the forwarded-headers middleware replaces with
        /// the real client only for requests from OASIS.Security.TrustedProxyNetworks (Startup; never parsed from the header here, so a client
        /// cannot choose it). An IPv6 client is grouped by its /64, because one subscriber owns the whole /64.
        /// </summary>
        public static string ClientKey(System.Net.IPAddress ip)
        {
            if (ip == null) return "unknown";
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6) return ip.ToString();
            var b = ip.GetAddressBytes(); Array.Clear(b, 8, 8);
            return new System.Net.IPAddress(b).ToString() + "/64";
        }
        private string ClientIp() => ClientKey(HttpContext.Connection.RemoteIpAddress);

        private bool SignedInRecently()
        {
            var header = Request.Headers.Authorization.ToString();
            if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                var jwt = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(header.Substring(7).Trim());   // already validated by the auth middleware
                // auth_time is set only by a real sign-in (password, DID, provider, second factor) and copied unchanged on refresh, so refreshing a stolen session does not make it look fresh.
                var at = jwt.Claims.FirstOrDefault(c => c.Type == "auth_time")?.Value;
                return long.TryParse(at, out var seconds) && DateTime.UtcNow - DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime <= RecentSignIn;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Removes a linked provider from the signed-in avatar (refused when it is the only way to sign in).</summary>
        [Authorize]
        [HttpDelete("{provider}")]
        public async Task<OASISHttpResponseMessage<IAvatar>> Unlink(string provider)
        {
            var result = await Program.AvatarManager.UnlinkExternalAccountAsync(AvatarId, provider);
            return HttpResponseHelper.FormatResponse(result, result.IsError ? HttpStatusCode.BadRequest : HttpStatusCode.OK);
        }
    }
}

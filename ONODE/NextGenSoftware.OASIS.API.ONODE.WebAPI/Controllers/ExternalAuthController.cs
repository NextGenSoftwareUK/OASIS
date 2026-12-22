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
        public static readonly ExternalAuthStore Store = new ExternalAuthStore();
        public static ExternalProviderClient Client = new ExternalProviderClient();
        private readonly ILogger<ExternalAuthController> _logger;
        public ExternalAuthController(ILogger<ExternalAuthController> logger) { _logger = logger; }

        private static ExternalProvidersSettings Config => OASISDNAManager.OASISDNA?.OASIS?.Security?.ExternalProviders ?? new ExternalProvidersSettings();
        private IExternalAvatarStore Avatars => new ExternalAvatarStore(Program.AvatarManager);
        private string PublicBase => (string.IsNullOrWhiteSpace(Config.PublicBaseUrl) ? $"{Request.Scheme}://{Request.Host}" : Config.PublicBaseUrl).TrimEnd('/');
        private string CallbackUrl(string provider) => $"{PublicBase}/api/avatar/external/{provider}/callback";

        public class StartRequest { public string ReturnUrl { get; set; } public bool Link { get; set; } }
        public class StartResponse { public string AuthorizeUrl { get; set; } }
        public class TicketRequest { public string Ticket { get; set; } }
        public class ExternalResultResponse { public string Status { get; set; } public string Message { get; set; } public string ErrorCode { get; set; } public string Provider { get; set; } public string Email { get; set; } public IAvatar Avatar { get; set; } }

        private void setTokenCookie(string token) => AvatarSessionCookie.Append(HttpContext, token);
        private string ipAddress() => Request.Headers.ContainsKey("X-Forwarded-For") ? Request.Headers["X-Forwarded-For"].ToString() : HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? string.Empty;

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
            var link = Guid.Empty;
            if (request.Link)
            {
                if (Avatar == null) return Unauthorized(new { error = "sign_in_required_to_link" });
                link = Avatar.Id;
            }
            var (verifier, challenge) = ExternalProviderClient.NewPkce();
            var flow = Store.StartFlow(def.Name, request.ReturnUrl, link, def.UsesPkce ? verifier : null);
            return Ok(new StartResponse { AuthorizeUrl = Client.BuildAuthorizeUrl(def, s, CallbackUrl(def.Name), flow, def.UsesPkce ? challenge : null) });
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
            ExternalOutcome outcome;
            try
            {
                if (!string.IsNullOrEmpty(providerError) || string.IsNullOrEmpty(code)) outcome = ExternalOutcome.Fail("EXTERNAL_DENIED", "The sign-in was cancelled or refused at the provider.");
                else
                {
                    var def = ExternalProviderCatalog.All[flow.Provider];
                    var identity = await Client.ExchangeAsync(def, ExternalProviderCatalog.SettingsFor(Config, def.Name), code, CallbackUrl(def.Name), flow);
                    outcome = await ExternalSignInPolicy.ResolveAsync(identity, flow.LinkAvatarId, ipAddress(), Avatars);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "External sign-in with {Provider} failed", flow.Provider);
                outcome = ExternalOutcome.Fail("EXTERNAL_FAILED", "The sign-in with the provider could not be completed.");
            }
            var ticket = Store.IssueTicket(outcome);
            var sep = flow.ReturnUrl.Contains('?') ? "&" : "?";
            return Redirect($"{flow.ReturnUrl}{sep}external_ticket={ticket.Id}&provider={Uri.EscapeDataString(flow.Provider)}");
        }

        /// <summary>Exchanges the one-time ticket for the result (the avatar session when signed in). Single use, two minutes.</summary>
        [HttpPost("redeem")]
        public IActionResult Redeem([FromBody] TicketRequest request)
        {
            var t = Store.TakeTicket(request?.Ticket);
            if (t == null) return BadRequest(new { error = "invalid_or_expired_ticket" });
            var o = t.Outcome;
            if (o.Avatar?.RefreshToken != null) setTokenCookie(o.Avatar.RefreshToken);
            return Ok(new ExternalResultResponse { Status = o.Status, Message = o.Message, ErrorCode = o.ErrorCode, Provider = o.Identity?.Provider, Email = o.Identity?.Email, Avatar = o.Avatar });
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

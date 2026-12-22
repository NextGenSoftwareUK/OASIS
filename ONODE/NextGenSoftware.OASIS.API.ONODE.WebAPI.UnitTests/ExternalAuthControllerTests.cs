using System;
using System.IdentityModel.Tokens.Jwt;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>The browser binding (review H2): a flow can only be finished, and a ticket only redeemed, by the browser that started it.</summary>
    [Collection("COSMIC hosted global state")]
    public class ExternalAuthControllerTests : IDisposable
    {
        private readonly OASISDNA _previous = OASISDNAManager.OASISDNA;
        public ExternalAuthControllerTests()
        {
            OASISDNAManager.OASISDNA = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings { ExternalProviders = new ExternalProvidersSettings {
                PublicBaseUrl = "https://api.example", AllowedReturnOrigins = new[] { "https://app.example" },
                Google = new ExternalProviderSettings { Enabled = true, ClientId = "c", ClientSecret = "s" } } } } };
        }
        public void Dispose() => OASISDNAManager.OASISDNA = _previous;

        private static ExternalAuthController Controller(string cookie = null, string bearer = null, IAvatar avatar = null)
        {
            var http = new DefaultHttpContext();
            http.Request.Scheme = "https"; http.Request.Host = new HostString("api.example");
            if (cookie != null) http.Request.Headers.Cookie = $"{ExternalAuthController.BindingCookie}={cookie}";
            if (bearer != null) http.Request.Headers.Authorization = "Bearer " + bearer;
            if (avatar != null) http.Items["Avatar"] = avatar;
            return new ExternalAuthController(NullLogger<ExternalAuthController>.Instance) { ControllerContext = new ControllerContext { HttpContext = http } };
        }
        private static IAvatar Av(Guid id) { var m = new Mock<IAvatar>(); m.SetupGet(a => a.Id).Returns(id); return m.Object; }

        [Fact]
        public void Start_sets_an_http_only_binding_cookie_whose_hash_is_stored_on_the_flow()
        {
            var c = Controller();
            var r = c.Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after" }) as OkObjectResult;
            r.Should().NotBeNull();
            var url = ((ExternalAuthController.StartResponse)r.Value).AuthorizeUrl;
            var state = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["state"];
            var cookie = c.Response.Headers.SetCookie.ToString();
            cookie.ToLowerInvariant().Should().Contain("httponly").And.Contain("secure").And.Contain("samesite=none");
            var binding = cookie.Split(';')[0].Split('=')[1];
            var flow = ExternalAuthController.Store.TakeFlow(state);
            ExternalAuthStore.HashMatches(flow.ChallengeHash, binding).Should().BeTrue();
        }

        [Fact]
        public async Task A_callback_without_the_binding_cookie_is_refused_and_does_not_redirect()
        {
            var state = Begin(out _);
            var result = await Controller().CallbackGet("google", "code", state, null);
            result.Should().BeOfType<BadRequestObjectResult>();
        }

        [Fact]
        public async Task A_callback_with_another_browsers_cookie_is_refused()
        {
            var state = Begin(out _);
            var result = await Controller(cookie: ExternalAuthStore.NewBinding()).CallbackGet("google", "code", state, null);
            result.Should().BeOfType<BadRequestObjectResult>();
        }

        [Fact]
        public async Task The_matching_browser_is_redirected_with_the_ticket_in_the_fragment_and_no_referrer()
        {
            var state = Begin(out var binding);
            var c = Controller(cookie: binding);
            var result = await c.CallbackGet("google", null, state, "access_denied");   // a provider refusal still redirects (as an error ticket)
            var redirect = result.Should().BeOfType<RedirectResult>().Subject;
            redirect.Url.Should().StartWith("https://app.example/after#external_ticket=").And.NotContain("?external_ticket");
            c.Response.Headers["Referrer-Policy"].ToString().Should().Be("no-referrer");
        }

        [Fact]
        public async Task A_ticket_cannot_be_redeemed_from_another_browser()
        {
            var flow = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", Guid.Empty, null, ExternalAuthStore.Sha256Hex("mine"));
            var ticket = ExternalAuthController.Store.IssueFailure(ExternalOutcome.Fail("X", "x"), flow);
            var other = await Controller(cookie: "someone-elses").Redeem(new ExternalAuthController.TicketRequest { Ticket = ticket.Id });
            other.Should().BeOfType<BadRequestObjectResult>();
            // the ticket was spent by the failed attempt: even the right browser cannot use it now
            var again = await Controller(cookie: "mine").Redeem(new ExternalAuthController.TicketRequest { Ticket = ticket.Id });
            again.Should().BeOfType<BadRequestObjectResult>();
        }

        [Fact]
        public async Task The_right_browser_redeems_a_ticket_once()
        {
            var flow = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", Guid.Empty, null, ExternalAuthStore.Sha256Hex("mine"));
            var ticket = ExternalAuthController.Store.IssueFailure(ExternalOutcome.Fail("EXTERNAL_DENIED", "no"), flow);
            var ok = await Controller(cookie: "mine").Redeem(new ExternalAuthController.TicketRequest { Ticket = ticket.Id });
            ok.Should().BeOfType<OkObjectResult>();
            (await Controller(cookie: "mine").Redeem(new ExternalAuthController.TicketRequest { Ticket = ticket.Id })).Should().BeOfType<BadRequestObjectResult>();
        }

        [Fact]
        public async Task A_link_ticket_needs_the_avatar_that_started_it()
        {
            var owner = Guid.NewGuid();
            var flow = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", owner, null, ExternalAuthStore.Sha256Hex("mine"));
            var ticket = ExternalAuthController.Store.IssueTicket(new ExternalIdentity { Provider = "google", Subject = "s", Email = "a@b.c", EmailVerified = true }, flow);
            var notSignedIn = await Controller(cookie: "mine").Redeem(new ExternalAuthController.TicketRequest { Ticket = ticket.Id });
            notSignedIn.Should().BeOfType<UnauthorizedObjectResult>();

            var flow2 = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", owner, null, ExternalAuthStore.Sha256Hex("mine"));
            var ticket2 = ExternalAuthController.Store.IssueTicket(new ExternalIdentity { Provider = "google", Subject = "s", Email = "a@b.c", EmailVerified = true }, flow2);
            var someoneElse = await Controller(cookie: "mine", avatar: Av(Guid.NewGuid())).Redeem(new ExternalAuthController.TicketRequest { Ticket = ticket2.Id });
            someoneElse.Should().BeOfType<UnauthorizedObjectResult>();
        }

        [Fact]
        public async Task Linking_needs_a_recent_sign_in()
        {
            var owner = Guid.NewGuid();
            string Token(DateTime issued) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims: new[] { new System.Security.Claims.Claim("id", owner.ToString()) },
                notBefore: issued.AddMinutes(-1), expires: issued.AddHours(1), signingCredentials: new SigningCredentials(new SymmetricSecurityKey(new byte[32]), SecurityAlgorithms.HmacSha256),
                issuer: null) { Payload = { ["iat"] = new DateTimeOffset(issued).ToUnixTimeSeconds() } });
            var flow = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", owner, null, ExternalAuthStore.Sha256Hex("mine"));
            var ticket = ExternalAuthController.Store.IssueTicket(new ExternalIdentity { Provider = "google", Subject = "s", Email = "a@b.c", EmailVerified = true }, flow);
            var stale = await Controller(cookie: "mine", bearer: Token(DateTime.UtcNow.AddHours(-3)), avatar: Av(owner)).Redeem(new ExternalAuthController.TicketRequest { Ticket = ticket.Id });
            stale.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        }

        [Fact]
        public void Without_a_public_base_url_start_refuses_instead_of_trusting_the_host_header()
        {
            OASISDNAManager.OASISDNA.OASIS.Security.ExternalProviders.PublicBaseUrl = "";
            var r = Controller().Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after" });
            r.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(503);
        }

        [Fact]
        public void Start_is_refused_when_the_open_flow_cap_is_reached()
        {
            var original = ExternalAuthController.Store;
            try
            {
                ExternalAuthController.Store = new ExternalAuthStore();
                for (var i = 0; i < ExternalAuthStore.MaxOpenFlows; i++) ExternalAuthController.Store.StartFlow("google", "https://x/", Guid.Empty, null, "h");
                var r = Controller().Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after" });
                r.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(429);
            }
            finally { ExternalAuthController.Store = original; }
        }

        private static string Begin(out string binding)
        {
            var c = Controller();
            var ok = (OkObjectResult)c.Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after" });
            binding = c.Response.Headers.SetCookie.ToString().Split(';')[0].Split('=')[1];
            return System.Web.HttpUtility.ParseQueryString(new Uri(((ExternalAuthController.StartResponse)ok.Value).AuthorizeUrl).Query)["state"];
        }
    }
}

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
    /// <summary>The page binding (review H2, N2): a ticket can only be redeemed by the page that holds the verifier it started the flow with. No cookies are involved.</summary>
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

        private static string V(string v = "my-secret-verifier-0123456789abcdef0123") => v;
        private static string Ch(string v = null) => ExternalAuthStore.Sha256Hex(v ?? V());

        private static ExternalAuthController Controller(string bearer = null, IAvatar avatar = null, string xff = null)
        {
            var http = new DefaultHttpContext();
            http.Request.Scheme = "https"; http.Request.Host = new HostString("api.example");
            if (bearer != null) http.Request.Headers.Authorization = "Bearer " + bearer;
            if (xff != null) http.Request.Headers["X-Forwarded-For"] = xff;
            if (avatar != null) http.Items["Avatar"] = avatar;
            return new ExternalAuthController(NullLogger<ExternalAuthController>.Instance) { ControllerContext = new ControllerContext { HttpContext = http } };
        }
        private static IAvatar Av(Guid id) { var m = new Mock<IAvatar>(); m.SetupGet(a => a.Id).Returns(id); return m.Object; }
        private static ExternalAuthController.TicketRequest Redeem(string ticket, string verifier) => new() { Ticket = ticket, Verifier = verifier };
        private static ExternalIdentity Ident() => new() { Provider = "google", Subject = "s", Email = "a@b.c", EmailVerified = true };

        [Fact]
        public void Start_needs_a_challenge_and_sets_no_cookie()
        {
            var c = Controller();
            c.Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after" }).Should().BeOfType<BadRequestObjectResult>();
            c.Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = "short" }).Should().BeOfType<BadRequestObjectResult>();
            var ok = c.Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() }).Should().BeOfType<OkObjectResult>().Subject;
            var res = (ExternalAuthController.StartResponse)ok.Value;
            c.Response.Headers.ContainsKey("Set-Cookie").Should().BeFalse();   // works with third-party cookies blocked
            var flow = ExternalAuthController.Store.TakeFlow(res.State);
            flow.ChallengeHash.Should().Be(Ch());
        }

        [Fact]
        public async Task The_callback_redirects_with_the_ticket_and_flow_in_the_fragment_and_no_referrer()
        {
            var state = Begin();
            var c = Controller();
            var result = await c.CallbackGet("google", null, state, "access_denied");   // a provider refusal still redirects (as an error ticket)
            var redirect = result.Should().BeOfType<RedirectResult>().Subject;
            redirect.Url.Should().StartWith("https://app.example/after#external_ticket=").And.Contain("&flow=" + state).And.NotContain("?external_ticket");
            c.Response.Headers["Referrer-Policy"].ToString().Should().Be("no-referrer");
        }

        [Fact]
        public async Task A_ticket_cannot_be_redeemed_without_or_with_the_wrong_verifier()
        {
            var flow = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", Guid.Empty, null, Ch());
            var ticket = ExternalAuthController.Store.IssueFailure(ExternalOutcome.Fail("X", "x"), flow);
            (await Controller().Redeem(Redeem(ticket.Id, "another-browsers-verifier-0123456789abcdef"))).Should().BeOfType<BadRequestObjectResult>();
            // spent by the failed attempt: even the right page cannot use it now
            (await Controller().Redeem(Redeem(ticket.Id, V()))).Should().BeOfType<BadRequestObjectResult>();
            var t2 = ExternalAuthController.Store.IssueFailure(ExternalOutcome.Fail("X", "x"), flow);
            (await Controller().Redeem(Redeem(t2.Id, null))).Should().BeOfType<BadRequestObjectResult>();
        }

        [Fact]
        public async Task The_page_holding_the_verifier_redeems_a_ticket_once()
        {
            var flow = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", Guid.Empty, null, Ch());
            var ticket = ExternalAuthController.Store.IssueFailure(ExternalOutcome.Fail("EXTERNAL_DENIED", "no"), flow);
            (await Controller().Redeem(Redeem(ticket.Id, V()))).Should().BeOfType<OkObjectResult>();
            (await Controller().Redeem(Redeem(ticket.Id, V()))).Should().BeOfType<BadRequestObjectResult>();
        }

        [Fact]
        public async Task A_link_ticket_needs_the_avatar_that_started_it()
        {
            var owner = Guid.NewGuid();
            var f1 = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", owner, null, Ch());
            var t1 = ExternalAuthController.Store.IssueTicket(Ident(), f1);
            (await Controller().Redeem(Redeem(t1.Id, V()))).Should().BeOfType<UnauthorizedObjectResult>();
            var f2 = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", owner, null, Ch());
            var t2 = ExternalAuthController.Store.IssueTicket(Ident(), f2);
            (await Controller(avatar: Av(Guid.NewGuid())).Redeem(Redeem(t2.Id, V()))).Should().BeOfType<UnauthorizedObjectResult>();
        }

        private static string Token(Guid owner, DateTime? authTime, DateTime issued)
        {
            var jwt = new JwtSecurityToken(claims: new[] { new System.Security.Claims.Claim("id", owner.ToString()) }, notBefore: issued.AddMinutes(-1), expires: issued.AddHours(1),
                signingCredentials: new SigningCredentials(new SymmetricSecurityKey(new byte[32]), SecurityAlgorithms.HmacSha256));
            jwt.Payload["iat"] = new DateTimeOffset(issued).ToUnixTimeSeconds();
            if (authTime.HasValue) jwt.Payload["auth_time"] = new DateTimeOffset(authTime.Value).ToUnixTimeSeconds();
            return new JwtSecurityTokenHandler().WriteToken(jwt);
        }

        [Theory]
        [InlineData(180, 0)]    // signed in 3 hours ago, token refreshed just now: iat is fresh, auth_time is not
        [InlineData(-1, 0)]     // no auth_time at all: unknown, so refused
        public async Task Linking_needs_a_recent_real_sign_in_and_a_refresh_does_not_count(int signedInMinutesAgo, int tokenAgeMinutes)
        {
            var owner = Guid.NewGuid();
            var flow = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", owner, null, Ch());
            var ticket = ExternalAuthController.Store.IssueTicket(Ident(), flow);
            var auth = signedInMinutesAgo < 0 ? (DateTime?)null : DateTime.UtcNow.AddMinutes(-signedInMinutesAgo);
            var r = await Controller(bearer: Token(owner, auth, DateTime.UtcNow.AddMinutes(-tokenAgeMinutes)), avatar: Av(owner)).Redeem(Redeem(ticket.Id, V()));
            r.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        }

        [Fact]
        public void Without_a_public_base_url_start_refuses_instead_of_trusting_the_host_header()
        {
            OASISDNAManager.OASISDNA.OASIS.Security.ExternalProviders.PublicBaseUrl = "";
            Controller().Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() })
                .Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(503);
        }

        [Fact]
        public void One_client_cannot_use_up_every_slot()
        {
            var original = ExternalAuthController.Store;
            try
            {
                ExternalAuthController.Store = new ExternalAuthStore();
                for (var i = 0; i < ExternalAuthStore.MaxOpenFlowsPerClient; i++)
                    Controller(xff: "9.9.9.9").Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() }).Should().BeOfType<OkObjectResult>();
                Controller(xff: "9.9.9.9").Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() })
                    .Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(429);
                Controller(xff: "1.1.1.1").Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() }).Should().BeOfType<OkObjectResult>();   // someone else still gets in
                Controller(xff: "spoofed, 9.9.9.9").Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() })
                    .Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(429);   // a client-supplied left entry does not change the address
            }
            finally { ExternalAuthController.Store = original; }
        }

        private static string Begin()
        {
            var ok = (OkObjectResult)Controller().Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() });
            return ((ExternalAuthController.StartResponse)ok.Value).State;
        }
    }
}

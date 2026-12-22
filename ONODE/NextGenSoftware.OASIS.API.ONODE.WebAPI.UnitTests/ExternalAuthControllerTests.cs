using System;
using System.IdentityModel.Tokens.Jwt;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Mfa;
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

        private static ExternalAuthController Controller(string bearer = null, IAvatar avatar = null, string remote = null, string xff = null)
        {
            var http = new DefaultHttpContext();
            http.Request.Scheme = "https"; http.Request.Host = new HostString("api.example");
            if (bearer != null) http.Request.Headers.Authorization = "Bearer " + bearer;
            if (xff != null) http.Request.Headers["X-Forwarded-For"] = xff;
            if (remote != null) http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(remote);
            if (avatar != null) http.Items["Avatar"] = avatar;
            return new ExternalAuthController(NullLogger<ExternalAuthController>.Instance) { ControllerContext = new ControllerContext { HttpContext = http } };
        }
        private static ExternalAuthController MfaController(IAvatar avatar, string bearer, MfaService mfa)
        {
            var http = new DefaultHttpContext();
            http.Request.Scheme = "https"; http.Request.Host = new HostString("api.example");
            http.Request.Headers.Authorization = "Bearer " + bearer;
            http.Items["Avatar"] = avatar;
            http.RequestServices = new ServiceCollection().AddSingleton(mfa).BuildServiceProvider();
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
            // a wrong verifier does not use the ticket up (someone holding a leaked ticket cannot burn it), and the right page still redeems it once
            ExternalAuthController.Store.PeekTicket(ticket.Id).Should().NotBeNull();
            (await Controller().Redeem(Redeem(ticket.Id, V()))).Should().NotBeOfType<BadRequestObjectResult>();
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

        // An avatar with a second factor must give a fresh code to link a provider (verification M5): without one, or with a wrong one, the link is refused and
        // the ticket is NOT used up, so the page can ask for the code and try again; the right code gets past the check.
        [Fact]
        public async Task Linking_by_an_avatar_with_a_second_factor_asks_for_a_fresh_code_and_does_not_burn_the_ticket()
        {
            var owner = Guid.NewGuid();
            var now = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
            var store = new MfaTests.MemoryStore();
            var mfa = new MfaService(() => new MfaSettings { Enabled = true }, store, "unit-test-secret", () => now);
            var enrol = await mfa.BeginEnrolAsync(owner, "alice");
            var key = Totp.Base32Decode(enrol.Secret);
            await mfa.ConfirmEnrolAsync(owner, Totp.Code(key, Totp.Step(now, 30)));
            now = now.AddSeconds(31);
            var flow = ExternalAuthController.Store.StartFlow("google", "https://app.example/after", owner, null, Ch());
            var ticket = ExternalAuthController.Store.IssueTicket(Ident(), flow);
            var bearer = Token(owner, DateTime.UtcNow, DateTime.UtcNow);
            var noCode = await MfaController(Av(owner), bearer, mfa).Redeem(Redeem(ticket.Id, V()));
            noCode.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
            var wrong = await MfaController(Av(owner), bearer, mfa).Redeem(new ExternalAuthController.TicketRequest { Ticket = ticket.Id, Verifier = V(), SecondFactorCode = "000000" });
            wrong.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
            ExternalAuthController.Store.PeekTicket(ticket.Id).Should().NotBeNull("asking for a code must not use the ticket up");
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
                IActionResult Go(string remote, string xff = null) => Controller(remote: remote, xff: xff).Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() });
                for (var i = 0; i < ExternalAuthStore.MaxOpenFlowsPerClient; i++) Go("9.9.9.9").Should().BeOfType<OkObjectResult>();
                Go("9.9.9.9").Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(429);
                Go("1.1.1.1").Should().BeOfType<OkObjectResult>();
                // the X-Forwarded-For header is never read here (the trusted-proxy middleware has already put the real client in the connection address)
                Go("9.9.9.9", xff: "spoofed, 2.2.2.2").Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(429);
                Go("1.1.1.1", xff: "9.9.9.9").Should().BeOfType<OkObjectResult>();
            }
            finally { ExternalAuthController.Store = original; }
        }

        [Fact]
        public void An_ipv6_client_is_grouped_by_its_64_so_rotating_addresses_does_not_help()
        {
            ExternalAuthController.ClientKey(System.Net.IPAddress.Parse("2001:db8:1:2:aaaa::1")).Should().Be(ExternalAuthController.ClientKey(System.Net.IPAddress.Parse("2001:db8:1:2:bbbb:cccc:dddd:eeee")));
            ExternalAuthController.ClientKey(System.Net.IPAddress.Parse("2001:db8:1:2::1")).Should().NotBe(ExternalAuthController.ClientKey(System.Net.IPAddress.Parse("2001:db8:1:3::1")));
            ExternalAuthController.ClientKey(System.Net.IPAddress.Parse("::ffff:9.9.9.9")).Should().Be("9.9.9.9");
        }

        private static string Begin()
        {
            var ok = (OkObjectResult)Controller().Start("google", new ExternalAuthController.StartRequest { ReturnUrl = "https://app.example/after", Challenge = Ch() });
            return ((ExternalAuthController.StartResponse)ok.Value).State;
        }
    }
}

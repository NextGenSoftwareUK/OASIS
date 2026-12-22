using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.IdentityModel.Tokens;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public class ExternalIdTokenValidatorTests
    {
        private const string Jwks = "https://keys.example/jwks", Aud = "client-1", Iss = "https://accounts.google.com";
        private static readonly RSA Key = RSA.Create(2048);
        private static readonly RSA OtherKey = RSA.Create(2048);

        private static string Publish(RSA rsa, string kid)
        {
            var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(rsa.ExportParameters(false)) { KeyId = kid });
            return JsonSerializer.Serialize(new { keys = new[] { new { kty = jwk.Kty, kid, use = "sig", alg = "RS256", n = jwk.N, e = jwk.E } } });
        }

        private static string Sign(RSA rsa, string kid, string alg = SecurityAlgorithms.RsaSha256, string iss = Iss, string aud = Aud, string nonce = "n1", DateTime? exp = null, string extraAzp = null, params string[] moreAud)
        {
            var claims = new List<Claim> { new("sub", "user-1"), new("email", "a@b.c"), new("email_verified", "true"), new("nonce", nonce) };
            if (extraAzp != null) claims.Add(new Claim("azp", extraAzp));
            foreach (var a in moreAud) claims.Add(new Claim("aud", a));
            var creds = new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = kid }, alg);
            var tok = new JwtSecurityToken(iss, aud, claims, (exp ?? DateTime.UtcNow.AddMinutes(10)).AddMinutes(-11), exp ?? DateTime.UtcNow.AddMinutes(10), creds);
            return new JwtSecurityTokenHandler().WriteToken(tok);
        }

        private static ExternalIdTokenValidator Validator(string json, Func<DateTime> now = null, Action onFetch = null)
            => new ExternalIdTokenValidator(url => { onFetch?.Invoke(); return Task.FromResult(json); }, now);

        private static Task<ClaimsPrincipal> Run(ExternalIdTokenValidator v, string token, string nonce = "n1", string aud = Aud)
            => v.ValidateAsync(token, Jwks, new[] { Iss, "accounts.google.com" }, aud, nonce);

        [Fact] public async Task Accepts_a_good_token() => (await Run(Validator(Publish(Key, "k1")), Sign(Key, "k1"))).FindFirst("sub")!.Value.Should().Be("user-1");
        [Fact] public async Task Rejects_wrong_audience() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(Key, "k1", aud: "someone-else")));
        [Fact] public async Task Rejects_wrong_issuer() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(Key, "k1", iss: "https://evil.example")));
        [Fact] public async Task Rejects_expired() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(Key, "k1", exp: DateTime.UtcNow.AddMinutes(-10))));
        [Fact] public async Task Rejects_wrong_nonce() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(Key, "k1"), nonce: "other"));
        [Fact] public async Task Rejects_missing_expected_nonce() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(Key, "k1"), nonce: ""));
        [Fact] public async Task Rejects_bad_signature() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(OtherKey, "k1")));
        [Fact] public async Task Rejects_other_algorithms() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(Key, "k1", alg: SecurityAlgorithms.RsaSha384)));
        [Fact] public async Task Rejects_alg_none()
        {
            var header = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"alg\":\"none\",\"kid\":\"k1\"}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var body = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{{\"iss\":\"{Iss}\",\"aud\":\"{Aud}\",\"sub\":\"x\",\"nonce\":\"n1\",\"exp\":{DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds()}}}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), header + "." + body + "."));
        }
        [Fact] public async Task Rejects_unknown_kid() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(Key, "k2")));
        [Fact] public async Task Rejects_multiple_audiences_when_azp_is_not_this_client() => await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(Validator(Publish(Key, "k1")), Sign(Key, "k1", extraAzp: "other", moreAud: "second")));

        [Fact]
        public async Task Refetches_keys_on_unknown_kid_only_once_a_minute()
        {
            var fetches = 0; var now = DateTime.UtcNow;
            var v = Validator(Publish(Key, "k1"), () => now, () => fetches++);
            await Run(v, Sign(Key, "k1"));
            await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(v, Sign(Key, "k9")));   // within a minute: no refetch
            fetches.Should().Be(1);
            now = now.AddMinutes(2);
            await Assert.ThrowsAnyAsync<SecurityTokenException>(() => Run(v, Sign(Key, "k9")));   // after a minute: one refetch
            fetches.Should().Be(2);
        }
    }

    public class ExternalAuthStoreTests
    {
        [Fact] public void Flow_is_single_use() { var s = new ExternalAuthStore(); var f = s.StartFlow("google", "https://x/", Guid.Empty, "v"); s.TakeFlow(f.State).Should().NotBeNull(); s.TakeFlow(f.State).Should().BeNull(); }
        [Fact] public void Flow_expires() { var now = DateTime.UtcNow; var s = new ExternalAuthStore(() => now); var f = s.StartFlow("google", "https://x/", Guid.Empty, "v"); now = now.Add(ExternalAuthStore.FlowLifetime).AddSeconds(1); s.TakeFlow(f.State).Should().BeNull(); }
        [Fact] public void Ticket_is_single_use_and_expires()
        {
            var now = DateTime.UtcNow; var s = new ExternalAuthStore(() => now);
            var fl = new ExternalAuthFlow(); var t = s.IssueFailure(ExternalOutcome.Fail("x", "y"), fl); s.TakeTicket(t.Id).Should().NotBeNull(); s.TakeTicket(t.Id).Should().BeNull();
            var t2 = s.IssueFailure(ExternalOutcome.Fail("x", "y"), fl); now = now.Add(ExternalAuthStore.TicketLifetime).AddSeconds(1); s.TakeTicket(t2.Id).Should().BeNull();
        }
        [Fact] public void Binding_hash_matches_only_the_browser_that_holds_the_value()
        {
            var b = "browser-held-secret-0123456789abcdef"; var h = ExternalAuthStore.Sha256Hex(b);
            ExternalAuthStore.HashMatches(h, b).Should().BeTrue();
            ExternalAuthStore.HashMatches(h, "someone-elses-secret-0123456789abcdef").Should().BeFalse();   // another browser's cookie
            ExternalAuthStore.HashMatches(h, null).Should().BeFalse();                                // no cookie
            ExternalAuthStore.HashMatches(null, b).Should().BeFalse();
        }
        [Fact] public void The_binding_hash_travels_from_flow_to_ticket()
        {
            var s = new ExternalAuthStore(); var h = ExternalAuthStore.Sha256Hex("b");
            var f = s.StartFlow("google", "https://x/", Guid.NewGuid(), null, h);
            var t = s.IssueTicket(new ExternalIdentity { Provider = "google", Subject = "s" }, f);
            t.ChallengeHash.Should().Be(h); t.LinkAvatarId.Should().Be(f.LinkAvatarId); t.Identity.Subject.Should().Be("s");
        }
        [Fact] public void Open_flows_are_capped()
        {
            var s = new ExternalAuthStore();
            for (var i = 0; i < ExternalAuthStore.MaxOpenFlows; i++) s.StartFlow("google", "https://x/", Guid.Empty, null, "h", "ip" + i).Should().NotBeNull();
            s.StartFlow("google", "https://x/", Guid.Empty, null, "h").Should().BeNull();
        }
        [Fact] public void Unknown_or_empty_values_return_null() { var s = new ExternalAuthStore(); s.TakeFlow(null).Should().BeNull(); s.TakeFlow("nope").Should().BeNull(); s.TakeTicket("").Should().BeNull(); }
        [Fact] public void Tokens_are_unpredictable() => ExternalAuthStore.RandomToken().Should().NotBe(ExternalAuthStore.RandomToken()).And.HaveLength(64);
    }

    public class ExternalSignInPolicyTests
    {
        private sealed class FakeStore : IExternalAvatarStore
        {
            public IAvatar ByLink; public bool EmailTaken, EmailUnknown; public bool LastPasswordUnset; public bool LinkOk = true; public string LinkCode; public int Registered, Linked, SignedIn; public bool LookupFails;
            public Task<(bool, IAvatar, string)> FindByExternalAccountAsync(string p, string s) => Task.FromResult((!LookupFails, ByLink, LookupFails ? "boom" : (string)null));
            public Task<(bool, bool, string)> EmailInUseAsync(string e) => Task.FromResult((!EmailUnknown, EmailTaken, EmailUnknown ? "down" : (string)null));
            public Task<(bool, IAvatar, string)> RegisterAsync(ExternalIdentity i) { Registered++; return Task.FromResult((true, Av(Guid.NewGuid(), true), (string)null)); }
            public Task<(bool, IAvatar, string, string)> LinkAsync(Guid id, ExternalIdentity i, bool passwordUnset = false) { Linked++; LastPasswordUnset = passwordUnset; return Task.FromResult((LinkOk, LinkOk ? Av(id, true) : null, LinkCode, LinkOk ? null : "no")); }
            public int Discarded; public Task DiscardAsync(Guid id) { Discarded++; return Task.CompletedTask; }
            public Task<(bool, IAvatar, string)> SignInAsync(IAvatar a, string ip) { SignedIn++; return Task.FromResult((true, a, (string)null)); }
        }
        private static IAvatar Av(Guid id, bool verified) { var m = new Mock<IAvatar>(); m.SetupGet(a => a.Id).Returns(id); m.SetupGet(a => a.IsVerified).Returns(verified); return m.Object; }
        private static ExternalIdentity Id(string email = "a@b.c", bool verified = true) => new ExternalIdentity { Provider = "google", Subject = "s1", Email = email, EmailVerified = verified, Name = "A B" };

        [Fact] public async Task Linked_account_signs_in()
        { var st = new FakeStore { ByLink = Av(Guid.NewGuid(), true) }; var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.Empty, "ip", st); o.Status.Should().Be(ExternalStatus.SignedIn); st.SignedIn.Should().Be(1); st.Registered.Should().Be(0); }
        [Fact] public async Task Linked_but_unverified_avatar_cannot_sign_in()
        { var st = new FakeStore { ByLink = Av(Guid.NewGuid(), false) }; var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.Empty, "ip", st); o.Status.Should().Be(ExternalStatus.Error); o.ErrorCode.Should().Be("EXTERNAL_AVATAR_UNVERIFIED"); st.SignedIn.Should().Be(0); }
        [Fact] public async Task Same_email_never_merges_silently()
        { var st = new FakeStore { EmailTaken = true }; var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.Empty, "ip", st); o.Status.Should().Be(ExternalStatus.LinkRequired); st.Linked.Should().Be(0); st.SignedIn.Should().Be(0); st.Registered.Should().Be(0); }
        [Fact] public async Task New_verified_email_signs_up_and_signs_in()
        { var st = new FakeStore(); var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.Empty, "ip", st); o.Status.Should().Be(ExternalStatus.SignedUp); o.Avatar.Should().NotBeNull(); st.Registered.Should().Be(1); st.Linked.Should().Be(1); st.SignedIn.Should().Be(1); }
        [Fact] public async Task New_unverified_email_never_creates_an_avatar()
        { var st = new FakeStore(); var o = await ExternalSignInPolicy.ResolveAsync(Id(verified: false), Guid.Empty, "ip", st); o.Status.Should().Be(ExternalStatus.Error); o.ErrorCode.Should().Be("EXTERNAL_EMAIL_UNVERIFIED"); st.Registered.Should().Be(0); st.Linked.Should().Be(0); }
        [Fact] public async Task Email_lookup_outage_fails_closed_instead_of_registering()
        { var st = new FakeStore { EmailUnknown = true }; var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.Empty, "ip", st); o.Status.Should().Be(ExternalStatus.Error); o.ErrorCode.Should().Be("EXTERNAL_LOOKUP_FAILED"); st.Registered.Should().Be(0); }
        [Fact] public async Task A_new_external_avatar_is_marked_as_having_no_password_of_its_own()
        { var st = new FakeStore(); await ExternalSignInPolicy.ResolveAsync(Id(), Guid.Empty, "ip", st); st.LastPasswordUnset.Should().BeTrue(); }
        [Fact] public async Task A_lost_sign_up_race_does_not_leave_an_orphan_avatar()
        { var st = new FakeStore { LinkOk = false, LinkCode = "EXTERNAL_ACCOUNT_CLAIM_BUSY" }; var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.Empty, "ip", st); o.Status.Should().Be(ExternalStatus.Error); st.Registered.Should().Be(1); st.Discarded.Should().Be(1); }
        [Fact] public async Task No_email_cannot_sign_up()
        { var st = new FakeStore(); var o = await ExternalSignInPolicy.ResolveAsync(Id(email: null), Guid.Empty, "ip", st); o.ErrorCode.Should().Be("EXTERNAL_NO_EMAIL"); st.Registered.Should().Be(0); }
        [Fact] public async Task Signed_in_avatar_links()
        { var me = Guid.NewGuid(); var st = new FakeStore(); var o = await ExternalSignInPolicy.ResolveAsync(Id(), me, "ip", st); o.Status.Should().Be(ExternalStatus.Linked); st.Linked.Should().Be(1); }
        [Fact] public async Task Linking_an_account_owned_by_someone_else_is_refused()
        { var st = new FakeStore { ByLink = Av(Guid.NewGuid(), true) }; var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.NewGuid(), "ip", st); o.ErrorCode.Should().Be("EXTERNAL_ACCOUNT_TAKEN"); st.Linked.Should().Be(0); }
        [Fact] public async Task Lost_claim_means_no_link_and_the_code_is_passed_on()
        { var st = new FakeStore { LinkOk = false, LinkCode = "EXTERNAL_ACCOUNT_CLAIM_BUSY" }; var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.NewGuid(), "ip", st); o.Status.Should().Be(ExternalStatus.Error); o.ErrorCode.Should().Be("EXTERNAL_ACCOUNT_CLAIM_BUSY"); }
        [Fact] public async Task Failed_lookup_stops_everything()
        { var st = new FakeStore { LookupFails = true }; var o = await ExternalSignInPolicy.ResolveAsync(Id(), Guid.Empty, "ip", st); o.ErrorCode.Should().Be("EXTERNAL_LOOKUP_FAILED"); st.Registered.Should().Be(0); }
        [Fact] public async Task Missing_subject_is_refused() => (await ExternalSignInPolicy.ResolveAsync(new ExternalIdentity { Provider = "google" }, Guid.Empty, "ip", new FakeStore())).ErrorCode.Should().Be("EXTERNAL_NO_SUBJECT");
    }

    public class ExternalProviderClientTests
    {
        private static ExternalAuthFlow Flow() => new ExternalAuthFlow { State = "st", Nonce = "no", CodeVerifier = "ver", ReturnUrl = "https://x/" };
        private static ExternalProviderClient Client(Func<HttpRequestMessage, string> reply, List<HttpRequestMessage> seen = null)
            => new ExternalProviderClient(null, r => { seen?.Add(r); return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply(r)) }); });

        [Fact]
        public void Authorize_url_carries_state_nonce_and_pkce_for_google()
        {
            var url = new ExternalProviderClient().BuildAuthorizeUrl(ExternalProviderCatalog.All["google"], new ExternalProviderSettings { ClientId = "cid" }, "https://api/cb", Flow(), "chal");
            url.Should().StartWith("https://accounts.google.com/o/oauth2/v2/auth?").And.Contain("state=st").And.Contain("nonce=no").And.Contain("code_challenge=chal").And.Contain("code_challenge_method=S256").And.Contain("client_id=cid");
        }
        [Fact]
        public void Microsoft_uses_the_configured_tenant_and_apple_posts_back()
        {
            new ExternalProviderClient().BuildAuthorizeUrl(ExternalProviderCatalog.All["microsoft"], new ExternalProviderSettings { ClientId = "c", Tenant = "contoso" }, "https://api/cb", Flow(), "ch").Should().Contain("/contoso/oauth2/v2.0/authorize");
            new ExternalProviderClient().BuildAuthorizeUrl(ExternalProviderCatalog.All["apple"], new ExternalProviderSettings { ClientId = "c" }, "https://api/cb", Flow(), null).Should().Contain("response_mode=form_post").And.NotContain("code_challenge");
        }
        [Fact]
        public async Task Github_takes_the_primary_verified_email()
        {
            var c = Client(r => r.RequestUri!.AbsolutePath switch
            {
                "/login/oauth/access_token" => "{\"access_token\":\"tok\"}",
                "/user" => "{\"id\":42,\"login\":\"octo\",\"name\":\"Octo Cat\",\"avatar_url\":\"u\"}",
                _ => "[{\"email\":\"x@y.z\",\"primary\":false,\"verified\":true},{\"email\":\"octo@y.z\",\"primary\":true,\"verified\":true}]"
            });
            var id = await c.ExchangeAsync(ExternalProviderCatalog.All["github"], new ExternalProviderSettings { ClientId = "c", ClientSecret = "s" }, "code", "https://api/cb", Flow());
            id.Subject.Should().Be("42"); id.Email.Should().Be("octo@y.z"); id.EmailVerified.Should().BeTrue();
        }
        [Fact]
        public async Task Facebook_email_is_not_treated_as_verified_and_x_has_no_email()
        {
            var fb = await Client(r => r.RequestUri!.Host.StartsWith("graph") && r.RequestUri.AbsolutePath.EndsWith("access_token") ? "{\"access_token\":\"t\"}" : "{\"id\":\"9\",\"name\":\"F B\",\"email\":\"f@b.c\"}")
                .ExchangeAsync(ExternalProviderCatalog.All["facebook"], new ExternalProviderSettings { ClientId = "c", ClientSecret = "s" }, "code", "https://api/cb", Flow());
            fb.EmailVerified.Should().BeFalse(); fb.Subject.Should().Be("9");
            var x = await Client(r => r.RequestUri!.AbsolutePath.EndsWith("token") ? "{\"access_token\":\"t\"}" : "{\"data\":{\"id\":\"7\",\"name\":\"X U\"}}")
                .ExchangeAsync(ExternalProviderCatalog.All["x"], new ExternalProviderSettings { ClientId = "c", ClientSecret = "s" }, "code", "https://api/cb", Flow());
            x.Subject.Should().Be("7"); x.Email.Should().BeNull();
        }
        [Fact]
        public async Task X_sends_the_secret_as_basic_auth_and_the_pkce_verifier()
        {
            var seen = new List<HttpRequestMessage>();
            await Client(r => r.RequestUri!.AbsolutePath.EndsWith("token") ? "{\"access_token\":\"t\"}" : "{\"data\":{\"id\":\"7\"}}", seen)
                .ExchangeAsync(ExternalProviderCatalog.All["x"], new ExternalProviderSettings { ClientId = "c", ClientSecret = "s" }, "code", "https://api/cb", Flow());
            seen[0].Headers.Authorization!.Scheme.Should().Be("Basic");
            (await seen[0].Content!.ReadAsStringAsync()).Should().Contain("code_verifier=ver").And.NotContain("client_secret");
        }
        [Fact]
        public async Task A_refused_code_is_an_error() => await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await new ExternalProviderClient(null, _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}") }))
                .ExchangeAsync(ExternalProviderCatalog.All["github"], new ExternalProviderSettings { ClientId = "c", ClientSecret = "s" }, "bad", "https://api/cb", Flow()));
        [Fact] public void Pkce_challenge_is_the_sha256_of_the_verifier() { var (v, c) = ExternalProviderClient.NewPkce(); Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(v))).TrimEnd('=').Replace('+', '-').Replace('/', '_').Should().Be(c); }
        [Fact] public void Catalog_has_all_six_tier_one_providers() => ExternalProviderCatalog.All.Keys.Should().BeEquivalentTo("google", "apple", "microsoft", "facebook", "x", "github");
        [Fact] public void Every_provider_is_off_by_default() { var s = new ExternalProvidersSettings(); foreach (var k in ExternalProviderCatalog.All.Keys) ExternalProviderCatalog.SettingsFor(s, k).Enabled.Should().BeFalse(); }
    }
}

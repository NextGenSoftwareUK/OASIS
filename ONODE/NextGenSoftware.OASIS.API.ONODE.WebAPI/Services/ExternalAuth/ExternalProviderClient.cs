using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth
{
    /// <summary>Builds the provider authorize URL and turns the callback code into a proven <see cref="ExternalIdentity"/>.</summary>
    public sealed class ExternalProviderClient
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _send;
        private readonly ExternalIdTokenValidator _validator;
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        public ExternalProviderClient(ExternalIdTokenValidator validator = null, Func<HttpRequestMessage, Task<HttpResponseMessage>> send = null)
        { _validator = validator ?? new ExternalIdTokenValidator(); _send = send ?? Http.SendAsync; }

        public static (string verifier, string challenge) NewPkce()
        {
            var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return (verifier, challenge);
        }

        private static string Fill(string url, ExternalProviderSettings s) => url.Replace("{tenant}", string.IsNullOrWhiteSpace(s.Tenant) ? "common" : s.Tenant);

        public string BuildAuthorizeUrl(ExternalProviderDefinition d, ExternalProviderSettings s, string redirectUri, ExternalAuthFlow flow, string pkceChallenge)
        {
            var q = new List<KeyValuePair<string, string>>
            {
                new("client_id", s.ClientId), new("redirect_uri", redirectUri), new("response_type", "code"), new("scope", d.Scopes), new("state", flow.State),
            };
            if (d.Kind == ExternalProviderKind.Oidc) q.Add(new("nonce", flow.Nonce));
            if (d.UsesPkce && pkceChallenge != null) { q.Add(new("code_challenge", pkceChallenge)); q.Add(new("code_challenge_method", "S256")); }
            if (d.Name == "apple") q.Add(new("response_mode", "form_post"));
            if (d.Name == "google") q.Add(new("prompt", "select_account"));
            return Fill(d.AuthorizeUrl, s) + "?" + string.Join("&", q.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
        }

        public async Task<ExternalIdentity> ExchangeAsync(ExternalProviderDefinition d, ExternalProviderSettings s, string code, string redirectUri, ExternalAuthFlow flow)
        {
            var secret = d.SecretFactory != null ? d.SecretFactory(s) : s.ClientSecret;
            var form = new List<KeyValuePair<string, string>> { new("grant_type", "authorization_code"), new("code", code), new("redirect_uri", redirectUri) };
            var req = new HttpRequestMessage(HttpMethod.Post, Fill(d.TokenUrl, s));
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (d.ClientSecretInBasicAuth) req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(s.ClientId + ":" + secret)));
            else { form.Add(new("client_id", s.ClientId)); form.Add(new("client_secret", secret)); }
            if (d.UsesPkce) form.Add(new("code_verifier", flow.CodeVerifier));
            if (d.ClientSecretInBasicAuth) form.Add(new("client_id", s.ClientId));
            req.Content = new FormUrlEncodedContent(form);
            using var resp = await _send(req).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"{d.Name} refused the code ({(int)resp.StatusCode}).");
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            if (d.Kind == ExternalProviderKind.Oidc)
            {
                var idToken = root.TryGetProperty("id_token", out var t) ? t.GetString() : null;
                var jwks = Fill(d.JwksUrl, s);
                var principal = await _validator.ValidateAsync(idToken, jwks, d.Issuers, s.ClientId, flow.Nonce).ConfigureAwait(false);
                string C(string n) => principal.Claims.FirstOrDefault(c => c.Type == n)?.Value;
                var verified = string.Equals(C("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
                if (d.Name == "microsoft") verified = string.Equals(C("xms_edov"), "true", StringComparison.OrdinalIgnoreCase) || string.Equals(C("xms_edov"), "1");
                return new ExternalIdentity { Provider = d.Name, Subject = C("sub"), Email = C("email"), EmailVerified = verified && !string.IsNullOrEmpty(C("email")), Name = C("name"), Picture = C("picture") };
            }

            var access = root.TryGetProperty("access_token", out var at) ? at.GetString() : null;
            if (string.IsNullOrEmpty(access)) throw new InvalidOperationException($"{d.Name} returned no access token.");
            var profile = await GetJsonAsync(d.ProfileUrl, access).ConfigureAwait(false);
            var p = profile.RootElement;
            string Str(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind != JsonValueKind.Null ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()) : null;
            var id = new ExternalIdentity { Provider = d.Name };
            switch (d.Name)
            {
                case "facebook": id.Subject = Str(p, "id"); id.Name = Str(p, "name"); id.Email = Str(p, "email"); break; // Facebook does not assert verification: stays unverified.
                case "x": { var data = p.TryGetProperty("data", out var dd) ? dd : default; id.Subject = Str(data, "id"); id.Name = Str(data, "name"); id.Picture = Str(data, "profile_image_url"); break; }  // X shares no email.
                case "github":
                    id.Subject = Str(p, "id"); id.Name = Str(p, "name") ?? Str(p, "login"); id.Picture = Str(p, "avatar_url");
                    using (var emails = await GetJsonAsync(d.EmailsUrl, access).ConfigureAwait(false))
                        foreach (var e in emails.RootElement.EnumerateArray())
                            if (Str(e, "primary") == "True" && Str(e, "verified") == "True") { id.Email = Str(e, "email"); id.EmailVerified = true; break; }
                    break;
            }
            return id;
        }

        private async Task<JsonDocument> GetJsonAsync(string url, string bearer)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            req.Headers.UserAgent.ParseAdd("OASIS-ExternalAuth/1.0");
            using var resp = await _send(req).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"Profile request failed ({(int)resp.StatusCode}).");
            return JsonDocument.Parse(body);
        }
    }
}

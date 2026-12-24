using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

/// <summary>
/// End-to-end test harness for the ONODE WebAPI subscription flow.
///
/// Required env vars:
///   ONODE_BASE_URL          - base URL of the ONODE API (default: http://localhost:5000)
///   OASIS_EMAIL             - email of the test avatar account
///   OASIS_PASSWORD          - password of the test avatar account
///   STRIPE_WEBHOOK_SECRET   - webhook signing secret (whsec_...) from Stripe Dashboard
///
/// Optional:
///   ONODE_JWT_TOKEN         - skip auto-login and use this JWT directly
///   STRIPE_PRICE_BRONZE     - Stripe price ID for bronze plan (used for checkout session test)
///   OIDC_REQUIRED           - "true": a 404 from the OIDC discovery document (OIDC off) is a failure, not a warning
///   OIDC_CLIENT_ID          - a client registered in OASIS.Security.Oidc.Clients, to run the whole sign-in flow
///   OIDC_REDIRECT_URI       - one of that client's registered redirect URIs
///   OIDC_CLIENT_SECRET      - that client's secret (confidential clients only)
///
/// What this tests:
///   1. Authenticate with the OASIS API and get a JWT
///   2. GET /subscription/plans   - verify 5 plans are returned
///   3. GET /subscription/subscriptions/me  - record pre-test plan
///   4. POST /subscription/checkout/session  - create a Stripe checkout session for bronze
///   5. Simulate Stripe checkout.session.completed webhook with valid HMAC signature
///   6. GET /subscription/subscriptions/me  - verify plan changed to bronze
///   7. Simulate customer.subscription.deleted webhook  - cancel the subscription
///   8. GET /subscription/subscriptions/me  - verify status changed to cancelled
///   9. Restore the original free plan via checkout/session
///  13. OAuth / OpenID Connect: discovery and key set; with OIDC_CLIENT_ID the full flow (client details, authorize with
///      S256 PKCE, token, ID token verified against the key set, userinfo, refresh)
/// </summary>
class Program
{
    static readonly string BaseUrl = Environment.GetEnvironmentVariable("ONODE_BASE_URL") ?? "http://localhost:5000";
    static readonly string Email = Environment.GetEnvironmentVariable("OASIS_EMAIL") ?? "";
    static readonly string Password = Environment.GetEnvironmentVariable("OASIS_PASSWORD") ?? "";
    static readonly string WebhookSecret = Environment.GetEnvironmentVariable("STRIPE_WEBHOOK_SECRET") ?? "";
    static readonly string WebhookTestToken = Environment.GetEnvironmentVariable("STRIPE_WEBHOOK_TEST_TOKEN") ?? "";
    static readonly string? PresetJwt = Environment.GetEnvironmentVariable("ONODE_JWT_TOKEN");

    static readonly HttpClient Http = new() { BaseAddress = new Uri(BaseUrl), Timeout = TimeSpan.FromSeconds(20) };
    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    static int _pass, _fail;
    static string? _jwt;
    static string? _avatarId;

    // ── Entry point ──────────────────────────────────────────────────────────

    static async Task<int> Main(string[] args)
    {
        Banner();
        CheckEnv();

        // ── 1. Auth ──────────────────────────────────────────────────────────
        await Section("1. Authentication");
        await Authenticate();
        if (_jwt == null)
        {
            Red("Cannot continue without a valid JWT. Set OASIS_EMAIL + OASIS_PASSWORD or ONODE_JWT_TOKEN.");
            return 1;
        }
        Http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _jwt);

        // ── 2. Plans ─────────────────────────────────────────────────────────
        await Section("2. GET /subscription/plans  (public)");
        var plans = await GetExpect("/api/subscription/plans", 200,
            "Plans endpoint returns 200",
            j => (j?["Result"] ?? j?["result"])?.AsArray().Count >= 5,
            "should return 5 plans");

        // ── 3. Pre-test subscription state ───────────────────────────────────
        await Section("3. Pre-test subscription state");
        var preTestSub = await GetExpect("/api/subscription/subscriptions/me", 200,
            "GET subscriptions/me returns 200",
            _ => true, "");
        var preTestPlan = ExtractPlanId(preTestSub);
        Console.WriteLine($"       Pre-test plan: {preTestPlan ?? "none (free)"}");

        // ── 4. Checkout session ───────────────────────────────────────────────
        await Section("4. POST /subscription/checkout/session  (bronze)");
        var checkoutBody = await PostExpect("/api/subscription/checkout/session",
            new { PlanId = "bronze", SuccessUrl = $"{BaseUrl}/success", CancelUrl = $"{BaseUrl}/cancel" },
            200, 500,  // 200 with Stripe key configured, 500 without
            "Create bronze checkout session",
            j => (j?["sessionUrl"] ?? j?["SessionUrl"]) != null || j?["message"]?.ToString()?.Contains("Stripe") == true || j?["Message"]?.ToString()?.Contains("Stripe") == true,
            "should return sessionUrl or indicate Stripe config issue");

        var sessionUrl = (checkoutBody?["sessionUrl"] ?? checkoutBody?["SessionUrl"])?.ToString();
        var sessionId = (checkoutBody?["sessionId"] ?? checkoutBody?["SessionId"])?.ToString();
        Console.WriteLine($"       SessionUrl: {sessionUrl ?? "(not returned — Stripe not configured or no price ID)"}");

        // ── 5. Simulate checkout.session.completed webhook ───────────────────
        await Section("5. Stripe webhook: checkout.session.completed");

        if (string.IsNullOrEmpty(WebhookSecret) && string.IsNullOrEmpty(WebhookTestToken))
        {
            Warn("Neither STRIPE_WEBHOOK_SECRET nor STRIPE_WEBHOOK_TEST_TOKEN set — skipping webhook tests.");
            Warn("Set STRIPE_WEBHOOK_TEST_TOKEN to a shared secret that also matches the server's env var.");
        }
        else
        {
            // Build a realistic checkout.session.completed event
            var fakeCheckoutSession = new
            {
                id = sessionId ?? $"cs_test_{Guid.NewGuid():N}",
                @object = "checkout.session",
                customer = $"cus_test_{Guid.NewGuid():N}[..8]",
                subscription = $"sub_test_{Guid.NewGuid():N}",
                payment_status = "paid",
                status = "complete",
                metadata = new Dictionary<string, string>
                {
                    ["avatar_id"] = _avatarId ?? "unknown",
                    ["plan_id"] = "bronze"
                }
            };

            await SendWebhook("checkout.session.completed",
                fakeCheckoutSession,
                "checkout.session.completed → UpsertSubscription called");

            // ── 6. Verify subscription is now bronze ──────────────────────────
            await Section("6. Verify subscription updated to bronze");
            await Task.Delay(500); // brief pause — webhook handler is async
            var postWebhookSub = await GetExpect("/api/subscription/subscriptions/me", 200,
                "GET subscriptions/me after webhook",
                j =>
                {
                    var arr = (j?["Result"] ?? j?["result"])?.AsArray();
                    if (arr == null || arr.Count == 0) return false;
                    var planId = (arr[0]?["PlanId"] ?? arr[0]?["planId"])?.ToString();
                    return planId == "bronze";
                },
                "PlanId should be 'bronze' after checkout.session.completed webhook");

            var postPlan = ExtractPlanId(postWebhookSub);
            Console.WriteLine($"       Post-webhook plan: {postPlan ?? "none — SAVE FAILED (check Railway logs for SaveSettingsAsync)"}");

            if (postPlan == "bronze")
            {
                Pass("  Subscription correctly shows bronze after webhook", HttpStatusCode.OK, "");
            }
            else
            {
                Fail("  Subscription plan after webhook",
                    $"Still '{postPlan ?? "none"}' — SaveSettingsAsync is not persisting! Check Railway logs.");
            }

            // ── 7. Simulate subscription.deleted webhook ──────────────────────
            await Section("7. Stripe webhook: customer.subscription.deleted");

            var fakeSubscription = new
            {
                id = $"sub_test_{Guid.NewGuid():N}",
                @object = "subscription",
                customer = $"cus_test_{Guid.NewGuid():N}",
                status = "canceled"
            };

            await SendWebhook("customer.subscription.deleted",
                fakeSubscription,
                "customer.subscription.deleted → status set to cancelled");

            // ── 8. Verify cancelled ───────────────────────────────────────────
            await Section("8. Verify subscription shows cancelled");
            await Task.Delay(500);
            var cancelledSub = await GetExpect("/api/subscription/subscriptions/me", 200,
                "GET subscriptions/me after deletion webhook",
                j =>
                {
                    var arr = (j?["Result"] ?? j?["result"])?.AsArray();
                    if (arr == null || arr.Count == 0) return true;
                    var status = (arr[0]?["Status"] ?? arr[0]?["status"])?.ToString();
                    return status == "cancelled" || status == "canceled";
                },
                "Status should be 'cancelled' after subscription.deleted webhook");

            // ── 9. Restore free plan ──────────────────────────────────────────
            await Section("9. Restore free plan");
            await PostExpect("/api/subscription/checkout/session",
                new { PlanId = "free", SuccessUrl = "/success" },
                200, 200,
                "Restore free plan",
                j => (j?["message"] ?? j?["Message"])?.ToString()?.Contains("activated") == true ||
                     (j?["sessionUrl"] ?? j?["SessionUrl"]) != null,
                "Free plan should activate immediately");

            await Task.Delay(300);
            var restoredSub = await GetExpect("/api/subscription/subscriptions/me", 200,
                "Verify restored to free",
                j =>
                {
                    var arr = (j?["Result"] ?? j?["result"])?.AsArray();
                    if (arr == null || arr.Count == 0) return true;
                    var planId = (arr[0]?["PlanId"] ?? arr[0]?["planId"])?.ToString();
                    return planId == "free" || planId == null;
                },
                "Plan should be free after restore");
        }

        // ── 10. Usage endpoint ────────────────────────────────────────────────
        await Section("10. GET /subscription/usage");
        await GetExpect("/api/subscription/usage", 200,
            "Usage endpoint returns currentMonth",
            j => j?["currentMonth"] != null,
            "should contain currentMonth field");

        // ── 11. Orders ────────────────────────────────────────────────────────
        await Section("11. GET /subscription/orders/me");
        await GetExpect("/api/subscription/orders/me", 200,
            "Orders endpoint returns result array",
            j => (j?["Result"] ?? j?["result"]) != null,
            "should contain result field");

        // ── 12. HyperDrive ────────────────────────────────────────────────────
        await Section("12. HyperDrive endpoints");
        await GetExpect("/api/subscription/hyperdrive-usage", 200,
            "GET hyperdrive-usage",
            j => (j?["Result"] ?? j?["result"]) != null || j?["isError"]?.GetValue<bool>() == false,
            "should return result or isError:false");

        await PostExpect("/api/subscription/check-hyperdrive-quota",
            new { OperationType = "Requests" },
            200, 200,
            "POST check-hyperdrive-quota (Requests)",
            j =>
            {
                var r = j?["Result"] ?? j?["result"];
                return r?["CanProceed"] != null || r?["canProceed"] != null;
            },
            "should return CanProceed");

        // ── 13. OAuth / OpenID Connect ────────────────────────────────────────
        await Section("13. OAuth / OpenID Connect");
        await OidcFlow();

        // ── Summary ───────────────────────────────────────────────────────────
        Summary();
        return _fail > 0 ? 1 : 0;
    }

    // ── OAuth / OpenID Connect ───────────────────────────────────────────────

    static async Task OidcFlow()
    {
        using var anonymous = new HttpClient { BaseAddress = new Uri(BaseUrl), Timeout = TimeSpan.FromSeconds(20) };
        var discoveryResponse = await anonymous.GetAsync("/.well-known/openid-configuration");
        if (discoveryResponse.StatusCode == HttpStatusCode.NotFound)
        {
            if (string.Equals(Environment.GetEnvironmentVariable("OIDC_REQUIRED"), "true", StringComparison.OrdinalIgnoreCase))
                Fail("  OIDC discovery document", "404: OIDC is not enabled on this instance (OIDC_REQUIRED=true)");
            else
                Warn("OIDC is not enabled on this instance (discovery answered 404): the OAuth steps did not run. Set OIDC_REQUIRED=true to fail instead.");
            return;
        }
        var discoveryText = await discoveryResponse.Content.ReadAsStringAsync();
        var discovery = TryParse(discoveryText);
        var issuer = discovery?["issuer"]?.GetValue<string>();
        var algs = discovery?["id_token_signing_alg_values_supported"]?.AsArray().Select(a => a?.GetValue<string>()).ToList();
        var pkce = discovery?["code_challenge_methods_supported"]?.AsArray().Select(a => a?.GetValue<string>()).ToList();
        if (discoveryResponse.StatusCode == HttpStatusCode.OK && !string.IsNullOrEmpty(issuer) && algs != null && algs.Contains("RS256") &&
            pkce != null && pkce.Contains("S256"))
            Pass("  OIDC discovery: issuer, RS256, S256", discoveryResponse.StatusCode, issuer!);
        else
        {
            Fail("  OIDC discovery: issuer, RS256, S256", $"{(int)discoveryResponse.StatusCode}: {discoveryText[..Math.Min(200, discoveryText.Length)]}");
            return;
        }

        var jwksResponse = await anonymous.GetAsync("/oauth/jwks");
        var jwksText = await jwksResponse.Content.ReadAsStringAsync();
        var keys = TryParse(jwksText)?["keys"]?.AsArray();
        var publicOnly = keys != null && keys.Count > 0 && keys.All(k => k?["kty"]?.GetValue<string>() == "RSA" && k?["kid"] != null &&
            new[] { "d", "p", "q", "dp", "dq", "qi", "k" }.All(part => k![part] == null));
        if (jwksResponse.StatusCode == HttpStatusCode.OK && publicOnly)
            Pass("  OIDC key set: RSA public keys only", jwksResponse.StatusCode, $"{keys!.Count} key(s)");
        else
        {
            Fail("  OIDC key set: RSA public keys only", $"{(int)jwksResponse.StatusCode}: {jwksText[..Math.Min(200, jwksText.Length)]}");
            return;
        }

        var clientId = Environment.GetEnvironmentVariable("OIDC_CLIENT_ID");
        var redirectUri = Environment.GetEnvironmentVariable("OIDC_REDIRECT_URI");
        var clientSecret = Environment.GetEnvironmentVariable("OIDC_CLIENT_SECRET");
        if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(redirectUri))
        {
            Warn("OIDC_CLIENT_ID and OIDC_REDIRECT_URI are not set: the sign-in flow (authorize, token, ID token, userinfo, refresh) did not run.");
            return;
        }

        const string scope = "openid profile email";
        var verifier = B64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = B64Url(RandomNumberGenerator.GetBytes(16));
        var nonce = B64Url(RandomNumberGenerator.GetBytes(16));
        string Q(string v) => Uri.EscapeDataString(v);

        // What the sign-in hub shows before the avatar approves.
        await GetExpect($"/oauth/authorize/client?client_id={Q(clientId)}&redirect_uri={Q(redirectUri)}&scope={Q(scope)}", 200,
            "GET /oauth/authorize/client", j => j?["client_id"]?.GetValue<string>() == clientId && j?["scopes"] != null, "names the client and scopes");

        // Authorize with the avatar's own session token; the answer is a redirect to the client with the code.
        using var noRedirect = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(BaseUrl), Timeout = TimeSpan.FromSeconds(20) };
        var authorize = new HttpRequestMessage(HttpMethod.Get,
            $"/oauth/authorize?response_type=code&client_id={Q(clientId)}&redirect_uri={Q(redirectUri)}&scope={Q(scope)}&state={state}&nonce={nonce}" +
            $"&code_challenge={challenge}&code_challenge_method=S256");
        authorize.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _jwt);
        var authorizeResponse = await noRedirect.SendAsync(authorize);
        var location = authorizeResponse.Headers.Location?.ToString() ?? "";
        var query = location.Contains('?') ? System.Web.HttpUtility.ParseQueryString(location[(location.IndexOf('?') + 1)..]) : null;
        var code = query?["code"];
        if (authorizeResponse.StatusCode == HttpStatusCode.Redirect && location.StartsWith(redirectUri, StringComparison.Ordinal) && !string.IsNullOrEmpty(code) && query?["state"] == state)
            Pass("  GET /oauth/authorize (S256 PKCE)", authorizeResponse.StatusCode, "code issued, state returned");
        else
        {
            Fail("  GET /oauth/authorize (S256 PKCE)", $"{(int)authorizeResponse.StatusCode} to '{(query?["error"] ?? location)}'");
            return;
        }

        var form = new List<KeyValuePair<string, string>>
        {
            new("grant_type", "authorization_code"), new("code", code!), new("redirect_uri", redirectUri), new("code_verifier", verifier), new("client_id", clientId),
        };
        if (!string.IsNullOrEmpty(clientSecret)) form.Add(new("client_secret", clientSecret));
        var tokenResponse = await anonymous.PostAsync("/oauth/token", new FormUrlEncodedContent(form));
        var tokens = TryParse(await tokenResponse.Content.ReadAsStringAsync());
        var accessToken = tokens?["access_token"]?.GetValue<string>();
        var idToken = tokens?["id_token"]?.GetValue<string>();
        var refreshToken = tokens?["refresh_token"]?.GetValue<string>();
        if (tokenResponse.StatusCode == HttpStatusCode.OK && accessToken != null && idToken != null && refreshToken != null)
            Pass("  POST /oauth/token (authorization_code)", tokenResponse.StatusCode, "access, refresh and ID tokens");
        else
        {
            Fail("  POST /oauth/token (authorization_code)", $"{(int)tokenResponse.StatusCode}: {tokens?["error"]}");
            return;
        }

        var idProblem = VerifyIdToken(idToken!, keys!, issuer!, clientId, nonce, out var subject);
        if (idProblem == null)
            Pass("  ID token verified with the key set (RS256)", HttpStatusCode.OK, $"sub {subject}");
        else
            Fail("  ID token verified with the key set (RS256)", idProblem);

        var userInfo = new HttpRequestMessage(HttpMethod.Get, "/oauth/userinfo");
        userInfo.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        var userInfoResponse = await anonymous.SendAsync(userInfo);
        var claims = TryParse(await userInfoResponse.Content.ReadAsStringAsync());
        if (userInfoResponse.StatusCode == HttpStatusCode.OK && claims?["sub"]?.GetValue<string>() == subject)
            Pass("  GET /oauth/userinfo", userInfoResponse.StatusCode, "sub matches the ID token");
        else
            Fail("  GET /oauth/userinfo", $"{(int)userInfoResponse.StatusCode}: {claims?["error"]}");

        var refreshForm = new List<KeyValuePair<string, string>> { new("grant_type", "refresh_token"), new("refresh_token", refreshToken!), new("client_id", clientId) };
        if (!string.IsNullOrEmpty(clientSecret)) refreshForm.Add(new("client_secret", clientSecret));
        var refreshResponse = await anonymous.PostAsync("/oauth/token", new FormUrlEncodedContent(refreshForm));
        var refreshed = TryParse(await refreshResponse.Content.ReadAsStringAsync());
        if (refreshResponse.StatusCode == HttpStatusCode.OK && refreshed?["access_token"] != null && refreshed?["refresh_token"]?.GetValue<string>() != refreshToken)
            Pass("  POST /oauth/token (refresh_token)", refreshResponse.StatusCode, "rotated");
        else
            Fail("  POST /oauth/token (refresh_token)", $"{(int)refreshResponse.StatusCode}: {refreshed?["error"]}");
    }

    /// <summary>Checks an ID token by hand: RS256 only, the key named by kid in the key set, the signature, iss, aud, exp and
    /// nonce. Returns why it fails, or null.</summary>
    static string? VerifyIdToken(string idToken, JsonArray keys, string issuer, string clientId, string nonce, out string? subject)
    {
        subject = null;
        var parts = idToken.Split('.');
        if (parts.Length != 3) return "not a signed JWT";
        var header = TryParse(Encoding.UTF8.GetString(FromB64Url(parts[0])));
        var payload = TryParse(Encoding.UTF8.GetString(FromB64Url(parts[1])));
        if (header?["alg"]?.GetValue<string>() != "RS256") return "alg is not RS256";
        var kid = header?["kid"]?.GetValue<string>();
        var jwk = keys.FirstOrDefault(k => k?["kid"]?.GetValue<string>() == kid);
        if (jwk == null) return $"kid '{kid}' is not in the key set";
        using var rsa = RSA.Create();
        rsa.ImportParameters(new RSAParameters { Modulus = FromB64Url(jwk["n"]!.GetValue<string>()), Exponent = FromB64Url(jwk["e"]!.GetValue<string>()) });
        if (!rsa.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), FromB64Url(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            return "the signature does not verify";
        if (payload?["iss"]?.GetValue<string>() != issuer) return "iss is not the discovery issuer";
        if (payload?["aud"]?.ToString() != clientId) return "aud is not the client";
        if (payload?["nonce"]?.GetValue<string>() != nonce) return "nonce does not match";
        if (DateTimeOffset.FromUnixTimeSeconds(payload?["exp"]?.GetValue<long>() ?? 0) <= DateTimeOffset.UtcNow) return "expired";
        subject = payload?["sub"]?.GetValue<string>();
        return null;
    }

    static JsonNode? TryParse(string text)
    {
        try { return JsonNode.Parse(text); } catch (JsonException) { return null; }
    }

    static string B64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static byte[] FromB64Url(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    // ── Auth ─────────────────────────────────────────────────────────────────

    static async Task Authenticate()
    {
        if (!string.IsNullOrEmpty(PresetJwt))
        {
            _jwt = PresetJwt;
            Console.WriteLine("  Using preset ONODE_JWT_TOKEN.");
            // Try to extract avatar id from the JWT claims
            _avatarId = ExtractAvatarIdFromJwt(_jwt);
            Pass("  JWT provided via env var", HttpStatusCode.OK, $"avatarId={_avatarId ?? "unknown"}");
            return;
        }

        if (string.IsNullOrEmpty(Email) || string.IsNullOrEmpty(Password))
        {
            Fail("  Cannot authenticate", "OASIS_EMAIL and OASIS_PASSWORD not set. Provide them or set ONODE_JWT_TOKEN.");
            return;
        }

        try
        {
            var response = await Http.PostAsJsonAsync("/api/avatar/authenticate",
                new { Username = Email, Email, Password });

            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                Fail("  POST /api/avatar/authenticate", $"{(int)response.StatusCode} — {body[..Math.Min(200, body.Length)]}");
                return;
            }

            var doc = JsonNode.Parse(body);
            // Response: { result: { result: { jwtToken, id, ... } } }
            var inner = doc?["result"]?["result"] ?? doc?["Result"]?["Result"] ?? doc?["result"] ?? doc?["Result"];
            _jwt = inner?["jwtToken"]?.ToString()
                ?? inner?["JwtToken"]?.ToString()
                ?? inner?["token"]?.ToString()
                ?? doc?["jwtToken"]?.ToString();

            _avatarId = inner?["id"]?.ToString()
                ?? inner?["Id"]?.ToString()
                ?? doc?["id"]?.ToString();

            if (_jwt == null)
            {
                Fail("  POST /api/avatar/authenticate", $"No JWT in response: {body[..Math.Min(300, body.Length)]}");
                return;
            }

            Pass("  POST /api/avatar/authenticate", response.StatusCode,
                $"avatarId={_avatarId ?? "unknown"}  jwt={_jwt[..Math.Min(20, _jwt.Length)]}...");
        }
        catch (Exception ex)
        {
            Fail("  POST /api/avatar/authenticate", ex.Message);
        }
    }

    // ── Stripe webhook simulation ─────────────────────────────────────────────

    static async Task SendWebhook(string eventType, object dataObject, string label)
    {
        try
        {
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var payload = BuildStripeEventPayload(eventType, dataObject, ts);

            var request = new HttpRequestMessage(HttpMethod.Post, "/api/subscription/webhooks/stripe");
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            // Prefer the test-token bypass (avoids secret mismatch between harness and server).
            // Fall back to real HMAC signature if no test token is configured.
            string sigHeader;
            if (!string.IsNullOrEmpty(WebhookTestToken))
            {
                request.Headers.Add("X-Webhook-Test-Token", WebhookTestToken);
                sigHeader = "(test-token bypass)";
            }
            else
            {
                sigHeader = ComputeStripeSignature(payload, WebhookSecret, ts);
                request.Headers.Add("Stripe-Signature", sigHeader);
            }

            // Debug output — uncomment to inspect exact payload and signature
            Console.WriteLine($"       [DBG] ts={ts}  sig={sigHeader[..Math.Min(80, sigHeader.Length)]}");
            Console.WriteLine($"       [DBG] payload={payload[..Math.Min(120, payload.Length)]}");

            var response = await Http.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();

            if (response.IsSuccessStatusCode)
                Pass($"  {label}", response.StatusCode, body[..Math.Min(100, body.Length)]);
            else
                Fail($"  {label}", $"{(int)response.StatusCode} — {body[..Math.Min(200, body.Length)]}");
        }
        catch (Exception ex)
        {
            Fail($"  {label}", ex.Message);
        }
    }

    /// <summary>
    /// Builds a minimal Stripe event envelope using the given Unix timestamp.
    /// </summary>
    static string BuildStripeEventPayload(string type, object dataObject, long ts)
    {
        // Stripe SDK requires pending_webhooks and request fields to deserialize without NullReferenceException
        var payload = new
        {
            id = $"evt_{Guid.NewGuid():N}",
            @object = "event",
            api_version = "2024-06-20",
            created = ts,
            type,
            livemode = false,
            pending_webhooks = 1,
            request = new { id = (string?)null, idempotency_key = (string?)null },
            data = new { @object = dataObject }
        };
        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }

    /// <summary>
    /// Computes a Stripe webhook signature: t=timestamp,v1=HMAC-SHA256(secret, "t.payload").
    /// Stripe.net EventUtility uses the full whsec_... string (including prefix) as the UTF-8 key.
    /// </summary>
    static string ComputeStripeSignature(string payload, string secret, long ts)
    {
        var signedPayload = $"{ts}.{payload}";
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        using var hmac = new HMACSHA256(keyBytes);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(signedPayload));
        var sig = Convert.ToHexString(hash).ToLower();
        return $"t={ts},v1={sig}";
    }

    // ── HTTP helpers ──────────────────────────────────────────────────────────

    static async Task<JsonNode?> GetExpect(string path, int expectedStatus, string label,
        Func<JsonNode?, bool> check, string checkDesc)
    {
        try
        {
            var response = await Http.GetAsync(path);
            var body = await response.Content.ReadAsStringAsync();
            var status = (int)response.StatusCode;

            JsonNode? doc = null;
            try { doc = JsonNode.Parse(body); } catch { }

            var statusOk = status == expectedStatus;
            var checkOk = check(doc);

            if (statusOk && checkOk)
                Pass($"  {label}", response.StatusCode, body[..Math.Min(120, body.Length)]);
            else
                Fail($"  {label}",
                    !statusOk ? $"Expected {expectedStatus} got {status}. Body: {body[..Math.Min(200, body.Length)]}"
                               : $"Body check failed ({checkDesc}): {body[..Math.Min(200, body.Length)]}");

            return doc;
        }
        catch (Exception ex) { Fail($"  {label}", ex.Message); return null; }
    }

    static async Task<JsonNode?> PostExpect(string path, object payload,
        int expectedStatus1, int expectedStatus2, string label,
        Func<JsonNode?, bool> check, string checkDesc)
    {
        try
        {
            var response = await Http.PostAsJsonAsync(path, payload);
            var body = await response.Content.ReadAsStringAsync();
            var status = (int)response.StatusCode;

            JsonNode? doc = null;
            try { doc = JsonNode.Parse(body); } catch { }

            var statusOk = status == expectedStatus1 || status == expectedStatus2;
            var checkOk = check(doc);

            if (statusOk && checkOk)
                Pass($"  {label}", response.StatusCode, body[..Math.Min(120, body.Length)]);
            else
                Fail($"  {label}",
                    !statusOk ? $"Expected {expectedStatus1}/{expectedStatus2} got {status}. Body: {body[..Math.Min(200, body.Length)]}"
                               : $"Body check failed ({checkDesc}): {body[..Math.Min(200, body.Length)]}");

            return doc;
        }
        catch (Exception ex) { Fail($"  {label}", ex.Message); return null; }
    }

    // ── Utility ───────────────────────────────────────────────────────────────

    static string? ExtractPlanId(JsonNode? doc)
    {
        var arr = (doc?["Result"] ?? doc?["result"])?.AsArray();
        if (arr == null || arr.Count == 0) return null;
        return (arr[0]?["PlanId"] ?? arr[0]?["planId"])?.ToString();
    }

    static string? ExtractAvatarIdFromJwt(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length < 2) return null;
            var payload = parts[1];
            // Pad base64url
            payload = payload.Replace('-', '+').Replace('_', '/');
            while (payload.Length % 4 != 0) payload += "=";
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            var doc = JsonNode.Parse(json);
            return doc?["sub"]?.ToString()
                ?? doc?["nameid"]?.ToString()
                ?? doc?["http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier"]?.ToString();
        }
        catch { return null; }
    }

    // ── Console output ────────────────────────────────────────────────────────

    static void Banner()
    {
        Console.WriteLine("╔══════════════════════════════════════════════════════════════════════╗");
        Console.WriteLine("║      OASIS SUBSCRIPTION END-TO-END TEST HARNESS  v3.0               ║");
        Console.WriteLine("║      Tests the full portal subscription signup flow                  ║");
        Console.WriteLine("╚══════════════════════════════════════════════════════════════════════╝");
        Console.WriteLine($"  Target : {BaseUrl}");
        Console.WriteLine($"  Email  : {(string.IsNullOrEmpty(Email) ? "(not set — use OASIS_EMAIL)" : Email)}");
        var webhookMode = !string.IsNullOrEmpty(WebhookTestToken) ? "test-token bypass"
            : !string.IsNullOrEmpty(WebhookSecret) ? "HMAC (whsec_***)"
            : "(not set — webhook tests will be skipped)";
        Console.WriteLine($"  Webhook: {webhookMode}");
        Console.WriteLine();
    }

    static void CheckEnv()
    {
        if (string.IsNullOrEmpty(PresetJwt) && (string.IsNullOrEmpty(Email) || string.IsNullOrEmpty(Password)))
            Warn("Neither ONODE_JWT_TOKEN nor OASIS_EMAIL+OASIS_PASSWORD are set. Auth tests will fail.");
        if (string.IsNullOrEmpty(WebhookSecret) && string.IsNullOrEmpty(WebhookTestToken))
            Warn("Neither STRIPE_WEBHOOK_SECRET nor STRIPE_WEBHOOK_TEST_TOKEN set. Webhook tests will be skipped.");
    }

    static Task Section(string title)
    {
        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"── {title}");
        Console.ResetColor();
        return Task.CompletedTask;
    }

    static void Pass(string label, HttpStatusCode code, string preview)
    {
        _pass++;
        Console.ForegroundColor = ConsoleColor.Green;
        Console.Write("  ✓ PASS");
        Console.ResetColor();
        var p = preview.Length > 80 ? preview[..80] + "…" : preview;
        Console.WriteLine($"  {label.TrimStart(),-58} {(int)code}  {p}");
    }

    static void Fail(string label, string reason)
    {
        _fail++;
        Console.ForegroundColor = ConsoleColor.Red;
        Console.Write("  ✗ FAIL");
        Console.ResetColor();
        Console.WriteLine($"  {label.TrimStart(),-58} {reason}");
    }

    static void Warn(string msg)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($"  ⚠  {msg}");
        Console.ResetColor();
    }

    static void Red(string msg)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗  {msg}");
        Console.ResetColor();
    }

    static void Summary()
    {
        Console.WriteLine();
        Console.WriteLine(new string('═', 72));
        Console.WriteLine($"  RESULT: {_pass} passed  {_fail} failed  ({_pass + _fail} total)");
        Console.ForegroundColor = _fail > 0 ? ConsoleColor.Red : ConsoleColor.Green;
        Console.WriteLine(_fail == 0 ? "  ALL TESTS PASSED" : $"  {_fail} TEST(S) FAILED");
        Console.ResetColor();
        Console.WriteLine();
        if (_fail > 0)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("  Troubleshooting subscription save failures:");
            Console.WriteLine("    1. Check Railway logs for 'SaveSettingsAsync failed'");
            Console.WriteLine("    2. Check Railway logs for 'NullReferenceException' in AvatarRepository");
            Console.WriteLine("    3. Verify STRIPE_WEBHOOK_SECRET matches the Stripe Dashboard webhook");
            Console.WriteLine("    4. Verify MongoDB is the active provider (check AutoFailOverProviders in OASISDNA)");
            Console.ResetColor();
        }
    }
}

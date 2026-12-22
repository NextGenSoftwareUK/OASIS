using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

/// <summary>
/// Harness for sign in with external providers against a running API (test-mode provider apps only).
///   dotnet run -- external-auth
/// Env: ONODE_BASE_URL (default http://localhost:5000), EXTERNAL_RETURN_URL (must be in ExternalProviders.AllowedReturnOrigins).
/// Checks: the provider list answers, every enabled provider returns an authorize URL with state and a return URL outside the allow-list is refused,
/// an unknown provider is 404 and a bogus ticket is refused. The browser step (log in at the provider) is the one manual action; the harness prints the URL.
/// </summary>
static class ExternalAuthHarness
{
    public static async Task<int> RunAsync()
    {
        var baseUrl = (Environment.GetEnvironmentVariable("ONODE_BASE_URL") ?? "http://localhost:5000").TrimEnd('/');
        var ret = Environment.GetEnvironmentVariable("EXTERNAL_RETURN_URL") ?? "https://oasisomniverse.one/";
        using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(30) };
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }

        var providers = await http.GetFromJsonAsync<string[]>("api/avatar/external/providers") ?? Array.Empty<string>();
        Console.WriteLine("Enabled providers: " + (providers.Length == 0 ? "(none)" : string.Join(", ", providers)));
        foreach (var p in providers)
        {
            var r = await http.PostAsJsonAsync($"api/avatar/external/{p}/start", new { returnUrl = ret });
            var body = await r.Content.ReadAsStringAsync();
            Check(r.IsSuccessStatusCode && body.Contains("state=") && body.Contains("authorizeUrl"), $"{p}: start returns an authorize URL with state");
            if (r.IsSuccessStatusCode) Console.WriteLine("   open in a browser: " + JsonDocument.Parse(body).RootElement.GetProperty("authorizeUrl").GetString());
            var evil = await http.PostAsJsonAsync($"api/avatar/external/{p}/start", new { returnUrl = "https://evil.example/" });
            Check((int)evil.StatusCode == 400, $"{p}: a return URL outside the allow-list is refused");
        }
        Check((int)(await http.PostAsJsonAsync("api/avatar/external/nope/start", new { returnUrl = ret })).StatusCode == 404, "unknown provider is 404");
        Check((int)(await http.PostAsJsonAsync("api/avatar/external/redeem", new { ticket = "bogus" })).StatusCode == 400, "a bogus ticket is refused");
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures == 0 ? 0 : 1;
    }
}

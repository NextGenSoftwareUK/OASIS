// Test harness for NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS: runs the real provider end to end against its live endpoint.
//
// Environment variables:
//   OASIS_DUNEANALYTICS_API_KEY: Dune API key.
//   OASIS_DUNEANALYTICS_QUERY_ID: Numeric id of a saved Dune query to execute (uses Dune credits).
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS;

static string? Req(string name) => Environment.GetEnvironmentVariable(name);
static string Opt(string name, string fallbackDefault) { var v = Environment.GetEnvironmentVariable(name); return string.IsNullOrWhiteSpace(v) ? fallbackDefault : v; }

string[] required = { "OASIS_DUNEANALYTICS_API_KEY", "OASIS_DUNEANALYTICS_QUERY_ID" };
var missing = required.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
if (missing.Length > 0)
{
    Console.Error.WriteLine("Missing required environment variable(s): " + string.Join(", ", missing));
    return 2;
}

var failed = 0;
async Task Step(string name, Func<Task<(bool Ok, string Detail)>> run)
{
    try
    {
        var (ok, detail) = await run();
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}: {detail}");
        if (!ok) failed++;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[FAIL] {name}: {ex.GetType().Name}: {ex.Message}");
        failed++;
    }
}

var provider = new DuneAnalyticsOASIS(Req("OASIS_DUNEANALYTICS_API_KEY"));
var activated = false;
await Step("Activate", async () => { var r = await provider.ActivateProviderAsync(); activated = !r.IsError && r.Result && provider.IsProviderActivated; return (activated, r.Message ?? ""); });
if (activated)
{
await Step("Saved queries list", async () => { var r = await provider.LoadAvatarByProviderKeyAsync("oasis"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (x.MetaData.ContainsKey("queries"), $"queries={x.MetaData["queries"]}"); });

await Step("Execute saved query", async () => { var r = await provider.LoadHolonAsync(Req("OASIS_DUNEANALYTICS_QUERY_ID")); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["row_count"]?.ToString()), $"rows={x.MetaData["row_count"]}"); });
}
await Step("Deactivate", async () => { var r = await provider.DeActivateProviderAsync(); return (!r.IsError, r.Message ?? "deactivated"); });

Console.WriteLine(failed == 0 ? "All steps succeeded." : $"{failed} step(s) failed.");
return failed == 0 ? 0 : 1;

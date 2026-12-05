// Test harness for NextGenSoftware.OASIS.API.Providers.SubqueryOASIS: runs the real provider end to end against its live endpoint.
//
// Environment variables:
//   OASIS_SUBQUERY_ENDPOINT_URL (optional): SubQuery GraphQL project URL (default https://api.subquery.network/sq/subquery/subql-starter/).
//   OASIS_SUBQUERY_API_KEY (optional): Optional SubQuery API key.
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.SubqueryOASIS;

static string? Req(string name) => Environment.GetEnvironmentVariable(name);
static string Opt(string name, string fallbackDefault) { var v = Environment.GetEnvironmentVariable(name); return string.IsNullOrWhiteSpace(v) ? fallbackDefault : v; }

string[] required = {  };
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

var provider = new SubqueryOASIS(Opt("OASIS_SUBQUERY_ENDPOINT_URL", "https://api.subquery.network/sq/subquery/subql-starter/"), Opt("OASIS_SUBQUERY_API_KEY", ""));
var activated = false;
await Step("Activate", async () => { var r = await provider.ActivateProviderAsync(); activated = !r.IsError && r.Result && provider.IsProviderActivated; return (activated, r.Message ?? ""); });
if (activated)
{
await Step("Transfers for account", async () => { var r = await provider.LoadHolonsForParentAsync("5GrwvaEF5zXb26Fz9rcQpDWS57CtERHpNehXCPcNoHGKutQY"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (x != null, $"{x.Count()} transfers"); });
}
await Step("Deactivate", async () => { var r = await provider.DeActivateProviderAsync(); return (!r.IsError, r.Message ?? "deactivated"); });

Console.WriteLine(failed == 0 ? "All steps succeeded." : $"{failed} step(s) failed.");
return failed == 0 ? 0 : 1;

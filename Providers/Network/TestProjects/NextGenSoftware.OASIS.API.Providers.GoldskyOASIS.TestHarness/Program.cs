// Test harness for NextGenSoftware.OASIS.API.Providers.GoldskyOASIS: runs the real provider end to end against its live endpoint.
//
// Environment variables:
//   OASIS_GOLDSKY_PROJECT_ID: Goldsky project id hosting the public subgraph.
//   OASIS_GOLDSKY_SUBGRAPH (optional): Subgraph name (default uniswap-v3).
//   OASIS_GOLDSKY_VERSION (optional): Subgraph version (default v0.0.1).
//   OASIS_GOLDSKY_API_KEY (optional): Optional bearer key for private subgraphs.
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.GoldskyOASIS;

static string? Req(string name) => Environment.GetEnvironmentVariable(name);
static string Opt(string name, string fallbackDefault) { var v = Environment.GetEnvironmentVariable(name); return string.IsNullOrWhiteSpace(v) ? fallbackDefault : v; }

string[] required = { "OASIS_GOLDSKY_PROJECT_ID" };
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

var provider = new GoldskyOASIS(Req("OASIS_GOLDSKY_PROJECT_ID"), Opt("OASIS_GOLDSKY_SUBGRAPH", "uniswap-v3"), Opt("OASIS_GOLDSKY_VERSION", "v0.0.1"), Opt("OASIS_GOLDSKY_API_KEY", ""));
var activated = false;
await Step("Activate", async () => { var r = await provider.ActivateProviderAsync(); activated = !r.IsError && r.Result && provider.IsProviderActivated; return (activated, r.Message ?? ""); });
if (activated)
{
await Step("Top tokens by TVL", async () => { var r = await provider.LoadAllHolonsAsync(); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (x.Any(), $"{x.Count()} tokens"); });

await Step("WETH token", async () => { var r = await provider.LoadHolonAsync("0xc02aaa39b223fe8d0a0e5c4f27ead9083c756cc2"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (x.MetaData.ContainsKey("symbol"), $"symbol={x.MetaData["symbol"]}"); });

await Step("Swaps by origin", async () => { var r = await provider.LoadHolonsForParentAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (x != null, $"{x.Count()} swaps"); });
}
await Step("Deactivate", async () => { var r = await provider.DeActivateProviderAsync(); return (!r.IsError, r.Message ?? "deactivated"); });

Console.WriteLine(failed == 0 ? "All steps succeeded." : $"{failed} step(s) failed.");
return failed == 0 ? 0 : 1;

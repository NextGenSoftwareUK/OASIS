// Test harness for NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS: runs the real provider end to end against its live endpoint.
//
// Environment variables:
//   OASIS_QUICKNODE_ENDPOINT_URL: Full QuickNode Ethereum mainnet HTTP endpoint URL (includes the token).
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS;

static string? Req(string name) => Environment.GetEnvironmentVariable(name);
static string Opt(string name, string fallbackDefault) { var v = Environment.GetEnvironmentVariable(name); return string.IsNullOrWhiteSpace(v) ? fallbackDefault : v; }

string[] required = { "OASIS_QUICKNODE_ENDPOINT_URL" };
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

var provider = new QuickNodeOASIS(Req("OASIS_QUICKNODE_ENDPOINT_URL"));
var activated = false;
await Step("Activate", async () => { var r = await provider.ActivateProviderAsync(); activated = !r.IsError && r.Result && provider.IsProviderActivated; return (activated, r.Message ?? ""); });
if (activated)
{
await Step("Balance and tokens", async () => { var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["eth_balance_wei"]?.ToString()) && x.MetaData["eth_balance_wei"]?.ToString() != "0x0", $"eth_balance_wei={x.MetaData["eth_balance_wei"]}"); });

await Step("Transaction by hash", async () => { var r = await provider.LoadHolonAsync("0x5c504ed432cb51138bcf09aa5e8a410dd4a1e204ef84bfed1be16dfba1b22060"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["from"]?.ToString()), $"from={x.MetaData["from"]} block={x.MetaData["block_number"]}"); });
}
await Step("Deactivate", async () => { var r = await provider.DeActivateProviderAsync(); return (!r.IsError, r.Message ?? "deactivated"); });

Console.WriteLine(failed == 0 ? "All steps succeeded." : $"{failed} step(s) failed.");
return failed == 0 ? 0 : 1;

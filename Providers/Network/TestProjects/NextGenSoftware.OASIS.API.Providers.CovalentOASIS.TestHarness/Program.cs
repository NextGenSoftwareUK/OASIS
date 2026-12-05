// Test harness for NextGenSoftware.OASIS.API.Providers.CovalentOASIS: runs the real provider end to end against its live endpoint.
//
// Environment variables:
//   OASIS_COVALENT_API_KEY: Covalent (GoldRush) API key.
//   OASIS_COVALENT_CHAIN (optional): Chain name (default eth-mainnet).
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.CovalentOASIS;

static string? Req(string name) => Environment.GetEnvironmentVariable(name);
static string Opt(string name, string fallbackDefault) { var v = Environment.GetEnvironmentVariable(name); return string.IsNullOrWhiteSpace(v) ? fallbackDefault : v; }

string[] required = { "OASIS_COVALENT_API_KEY" };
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

var provider = new CovalentOASIS(Req("OASIS_COVALENT_API_KEY"), Opt("OASIS_COVALENT_CHAIN", "eth-mainnet"));
var activated = false;
await Step("Activate", async () => { var r = await provider.ActivateProviderAsync(); activated = !r.IsError && r.Result && provider.IsProviderActivated; return (activated, r.Message ?? ""); });
if (activated)
{
await Step("Supported chains", async () => { var r = await provider.LoadAllHolonsAsync(); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (x.Any(), $"{x.Count()} chains"); });

await Step("Wallet balances", async () => { var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["items"]?.ToString()), $"total_quote={x.MetaData["total_quote"]}"); });

await Step("Transaction by hash", async () => { var r = await provider.LoadHolonAsync("0x5c504ed432cb51138bcf09aa5e8a410dd4a1e204ef84bfed1be16dfba1b22060"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["from"]?.ToString()), $"from={x.MetaData["from"]} block={x.MetaData["block_height"]}"); });
}
await Step("Deactivate", async () => { var r = await provider.DeActivateProviderAsync(); return (!r.IsError, r.Message ?? "deactivated"); });

Console.WriteLine(failed == 0 ? "All steps succeeded." : $"{failed} step(s) failed.");
return failed == 0 ? 0 : 1;

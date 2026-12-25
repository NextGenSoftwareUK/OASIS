// Test harness for NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS: runs the real provider end to end against its live endpoint.
//
// Environment variables:
//   OASIS_BLOCKSCOUT_BASE_URL (optional): Blockscout API v2 base URL (default https://api.blockscout.com/1/api/v2).
//   OASIS_BLOCKSCOUT_API_KEY: Blockscout API key from https://dev.blockscout.com (required by api.blockscout.com).
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS;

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

var provider = new BlockscoutOASIS(Opt("OASIS_BLOCKSCOUT_BASE_URL", BlockscoutApi.DefaultBaseUrl), Opt("OASIS_BLOCKSCOUT_API_KEY", ""));
var activated = false;
await Step("Activate", async () => { var r = await provider.ActivateProviderAsync(); activated = !r.IsError && r.Result && provider.IsProviderActivated; return (activated, r.Message ?? ""); });
if (activated)
{
await Step("Address", async () => { var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["balance"]?.ToString()) && x.MetaData["balance"]?.ToString() != "0", $"balance={x.MetaData["balance"]}"); });

await Step("Block 19000000", async () => { var r = await provider.LoadHolonAsync("19000000"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["hash"]?.ToString()), $"hash={x.MetaData["hash"]}"); });

await Step("Transaction by hash", async () => { var r = await provider.LoadHolonAsync("0x5c504ed432cb51138bcf09aa5e8a410dd4a1e204ef84bfed1be16dfba1b22060"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["from"]?.ToString()), $"from={x.MetaData["from"]} status={x.MetaData["status"]}"); });

await Step("Transactions for address", async () => { var r = await provider.LoadHolonsForParentAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (x.Any(), $"{x.Count()} transactions"); });
}
await Step("Deactivate", async () => { var r = await provider.DeActivateProviderAsync(); return (!r.IsError, r.Message ?? "deactivated"); });

Console.WriteLine(failed == 0 ? "All steps succeeded." : $"{failed} step(s) failed.");
return failed == 0 ? 0 : 1;

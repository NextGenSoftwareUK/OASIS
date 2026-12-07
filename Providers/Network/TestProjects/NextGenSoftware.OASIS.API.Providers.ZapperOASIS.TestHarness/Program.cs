// Test harness for NextGenSoftware.OASIS.API.Providers.ZapperOASIS: runs the real provider end to end against its live endpoint.
//
// Environment variables:
//   OASIS_ZAPPER_API_KEY: Zapper API key.
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.ZapperOASIS;

static string? Req(string name) => Environment.GetEnvironmentVariable(name);
static string Opt(string name, string fallbackDefault) { var v = Environment.GetEnvironmentVariable(name); return string.IsNullOrWhiteSpace(v) ? fallbackDefault : v; }

string[] required = { "OASIS_ZAPPER_API_KEY" };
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

var provider = new ZapperOASIS(Req("OASIS_ZAPPER_API_KEY"));
var activated = false;
await Step("Activate", async () => { var r = await provider.ActivateProviderAsync(); activated = !r.IsError && r.Result && provider.IsProviderActivated; return (activated, r.Message ?? ""); });
if (activated)
{
await Step("DeFi balances", async () => { var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["balances"]?.ToString()), $"{x.MetaData["balances"]?.ToString()?.Length} chars of balances"); });

await Step("NFTs owned", async () => { var r = await provider.LoadHolonAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"); if (r.IsError || r.Result == null) return (false, r.Message); var x = r.Result; return (!string.IsNullOrEmpty(x.MetaData["nft_count"]?.ToString()), $"nft_count={x.MetaData["nft_count"]}"); });
}
await Step("Deactivate", async () => { var r = await provider.DeActivateProviderAsync(); return (!r.IsError, r.Message ?? "deactivated"); });

Console.WriteLine(failed == 0 ? "All steps succeeded." : $"{failed} step(s) failed.");
return failed == 0 ? 0 : 1;

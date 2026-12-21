// StargateOASIS test harness: activates the real provider against its public endpoint, runs representative reads,
// prints each result and deactivates. Exit code 0 when every step succeeded, 1 otherwise, 2 when a required
// setting is missing (this provider's reads need no key, so every setting below is optional).
//
// Environment variables:
//   OASIS_STARGATE_API_KEY - optional; only quotes/build-user-steps need it, not exercised here
//   OASIS_STARGATE_API_URL - optional, default https://transfer.layerzero-api.com/v1
//   OASIS_STARGATE_ADDRESS - optional, default 0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045
//   OASIS_STARGATE_SCAN_API_URL - optional, default https://scan.layerzero-api.com/v1

using NextGenSoftware.OASIS.API.Providers.StargateOASIS;

static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

var provider = new NextGenSoftware.OASIS.API.Providers.StargateOASIS.StargateOASIS(Environment.GetEnvironmentVariable("OASIS_STARGATE_API_KEY"), Env("OASIS_STARGATE_API_URL", "https://transfer.layerzero-api.com/v1"), Env("OASIS_STARGATE_SCAN_API_URL", "https://scan.layerzero-api.com/v1"));
var steps = new List<(string Name, Func<NextGenSoftware.OASIS.API.Providers.StargateOASIS.StargateOASIS, Task<(bool Ok, string? Message, string Summary)>> Run)>
{
    ("GetTransfersByAddress", async p => { var r = await p.GetTransfersByAddressAsync(Env("OASIS_STARGATE_ADDRESS", "0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"), 5); var __t = (r.IsError, r.Message, r.Result == null ? "null" : $"{r.Result.Count} transfer(s)"); return (__t.Item1 == false && r.Result != null, __t.Item2, __t.Item3); }),
    ("GetTransfersBySourceTx(unknown hash)", async p => { var r = await p.GetTransfersBySourceTxAsync("0x0000000000000000000000000000000000000000000000000000000000000000"); var __t = (r.IsError, r.Message, r.Result == null ? "null" : $"{r.Result.Count} transfer(s)"); return (__t.Item1 == false && r.Result != null && r.Result.Count == 0, __t.Item2, __t.Item3); }),
    ("GetChains", async p => { var r = await p.GetChainsAsync(); var __t = (r.IsError, r.Message, r.IsError ? "" : $"{r.Result.GetArrayLength()} chain(s)"); return (__t.Item1 == false && !r.IsError && r.Result.GetArrayLength() > 0, __t.Item2, __t.Item3); }),
    ("GetTokens", async p => { var r = await p.GetTokensAsync(); var __t = (r.IsError, r.Message, r.IsError ? "" : $"{r.Result.GetArrayLength()} token(s)"); return (__t.Item1 == false && !r.IsError && r.Result.GetArrayLength() > 0, __t.Item2, __t.Item3); }),
};

var failed = 0;
async Task<bool> Run(string name, Func<Task<(bool Ok, string? Message, string Summary)>> step)
{
    try
    {
        var (ok, message, summary) = await step();
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}: {summary} {message}");
        if (!ok) failed++;
        return ok;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[FAIL] {name}: {ex.GetType().Name}: {ex.Message}");
        failed++;
        return false;
    }
}

if (await Run("ActivateProviderAsync", async () => { var r = await provider.ActivateProviderAsync(); return (!r.IsError && r.Result, r.Message, r.Result.ToString()); }))
{
    foreach (var (name, run) in steps)
        await Run(name, () => run(provider));
    await Run("DeActivateProviderAsync", async () => { var r = await provider.DeActivateProviderAsync(); return (!r.IsError && r.Result, r.Message, r.Result.ToString()); });
}

Console.WriteLine(failed == 0 ? "All steps succeeded." : $"{failed} step(s) failed.");
return failed == 0 ? 0 : 1;

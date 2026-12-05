// SynapseOASIS test harness: activates the real provider against its public endpoint, runs representative reads,
// prints each result and deactivates. Exit code 0 when every step succeeded, 1 otherwise, 2 when a required
// setting is missing (this provider's reads need no key, so every setting below is optional).
//
// Environment variables:
//   OASIS_SYNAPSE_API_URL - optional, default https://api.synapseprotocol.com

using NextGenSoftware.OASIS.API.Providers.SynapseOASIS;

static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

var provider = new NextGenSoftware.OASIS.API.Providers.SynapseOASIS.SynapseOASIS(Env("OASIS_SYNAPSE_API_URL", "https://api.synapseprotocol.com"));
var steps = new List<(string Name, Func<NextGenSoftware.OASIS.API.Providers.SynapseOASIS.SynapseOASIS, Task<(bool Ok, string? Message, string Summary)>> Run)>
{
    ("GetTransfersBySourceTx(unknown hash)", async p => { var r = await p.GetTransfersBySourceTxAsync("0x0000000000000000000000000000000000000000000000000000000000000000"); var __t = (r.IsError, r.Message, r.Result == null ? "null" : $"{r.Result.Count} transfer(s)"); return (__t.Item1 == false && r.Result != null && r.Result.Count == 0, __t.Item2, __t.Item3); }),
    ("GetBridgeQuotes USDC Ethereum->Arbitrum", async p => { var r = await p.GetBridgeQuotesAsync(1, "0xA0b86991c6218b36c1d19D4a2e9Eb0cE3606eB48", "1000000000", 42161, "0xaf88d065e77c8cC2239327C5EDb3A432268e5831"); var __t = (r.IsError, r.Message, r.IsError ? "" : r.Result.ToString().Substring(0, System.Math.Min(200, r.Result.ToString().Length))); return (__t.Item1 == false && !r.IsError, __t.Item2, __t.Item3); }),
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

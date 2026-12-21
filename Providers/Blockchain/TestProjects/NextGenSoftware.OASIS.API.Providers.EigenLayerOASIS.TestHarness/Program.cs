// EigenLayerOASIS test harness: activates the real provider against its public endpoint, runs representative reads,
// prints each result and deactivates. Exit code 0 when every step succeeded, 1 otherwise, 2 when a required
// setting is missing (this provider's reads need no key, so every setting below is optional).
//
// Environment variables:
//   OASIS_EIGENLAYER_RPC_URL - optional, default https://ethereum-rpc.publicnode.com
//   OASIS_EIGENLAYER_ADDRESS - optional, default 0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045

using NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS;

static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

var provider = new NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerOASIS(Env("OASIS_EIGENLAYER_RPC_URL", "https://ethereum-rpc.publicnode.com"));
var steps = new List<(string Name, Func<NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerOASIS, Task<(bool Ok, string? Message, string Summary)>> Run)>
{
    ("LoadAvatarByProviderKey(address)", async p => { var r = await p.LoadAvatarByProviderKeyAsync(Env("OASIS_EIGENLAYER_ADDRESS", "0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045")); var __t = (r.IsError, r.Message, r.Result == null ? "null" : $"{r.Result.Username}, {r.Result.MetaData?.Count} metadata field(s)"); return (__t.Item1 == false && !r.IsError && r.Result != null, __t.Item2, __t.Item3); }),
    ("LoadAvatarDetailByUsername(address)", async p => { var r = await p.LoadAvatarDetailByUsernameAsync(Env("OASIS_EIGENLAYER_ADDRESS", "0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045")); var __t = (r.IsError, r.Message, r.Result == null ? "null" : r.Result.Username); return (__t.Item1 == false && !r.IsError && r.Result != null, __t.Item2, __t.Item3); }),
    ("LoadHolon(non-operator is rejected)", async p => { var r = await p.LoadHolonAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"); return (r.IsError && r.Message.Contains("not a registered EigenLayer operator"), r.Message, r.IsError ? "rejected as expected" : "loaded (wrong)"); }),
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

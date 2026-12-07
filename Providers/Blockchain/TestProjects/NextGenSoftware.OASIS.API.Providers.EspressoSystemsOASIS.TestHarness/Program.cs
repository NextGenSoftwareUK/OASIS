// EspressoSystemsOASIS test harness: activates the real provider against an Espresso query service and runs real reads.
//
// Environment variables:
//   OASIS_ESPRESSOSYSTEMS_QUERY_URL  (optional) Query service base URL; default https://query.main.net.espresso.network/v0.
// No key is needed: the Espresso query service is public.
//
// Exit codes: 0 every step succeeded, 1 a step failed (2 is reserved for missing required keys; none are required).
using NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS;

var url = Environment.GetEnvironmentVariable("OASIS_ESPRESSOSYSTEMS_QUERY_URL") is { Length: > 0 } u ? u : "https://query.main.net.espresso.network/v0";
var provider = new EspressoSystemsOASIS(url);
var ok = true;
string latest = "";

async Task Step(string name, Func<Task<(bool IsError, string Detail)>> run)
{
    try
    {
        var (isError, detail) = await run();
        Console.WriteLine($"[{(isError ? "FAIL" : "PASS")}] {name}: {detail}");
        ok &= !isError;
    }
    catch (Exception ex) { Console.WriteLine($"[FAIL] {name}: {ex.GetType().Name}: {ex.Message}"); ok = false; }
}

await Step("ActivateProviderAsync", async () => { var r = await provider.ActivateProviderAsync(); return (r.IsError || !provider.IsProviderActivated, r.Message ?? "activated"); });
await Step("LoadAllHolonsAsync (latest 10 blocks)", async () =>
{
    var r = await provider.LoadAllHolonsAsync();
    if (r.IsError) return (true, r.Message);
    var blocks = r.Result.ToList();
    latest = blocks.Last().MetaData["height"].ToString()!;
    return (blocks.Count != 10, $"{blocks.Count} blocks, newest {latest} hash {blocks.Last().MetaData["hash"]}");
});
await Step("LoadHolonAsync (newest block)", async () => { var r = await provider.LoadHolonAsync(latest); return (r.IsError, r.IsError ? r.Message : $"block {r.Result.MetaData["height"]} at {r.Result.MetaData["timestamp"]} with {r.Result.MetaData["transaction_count"]} transactions"); });
await Step("LoadHolonsForParentAsync (newest block, namespace 33139)", async () => { var r = await provider.LoadHolonsForParentAsync($"{latest}:33139"); return (r.IsError, r.IsError ? r.Message : $"{r.Result.Count()} transactions"); });
await Step("DeActivateProviderAsync", async () => { var r = await provider.DeActivateProviderAsync(); return (r.IsError || provider.IsProviderActivated, r.Message ?? "deactivated"); });

Console.WriteLine(ok ? "All steps succeeded." : "One or more steps failed.");
return ok ? 0 : 1;

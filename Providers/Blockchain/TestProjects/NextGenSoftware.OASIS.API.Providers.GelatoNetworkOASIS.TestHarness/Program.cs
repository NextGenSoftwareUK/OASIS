// GelatoNetworkOASIS test harness: activates the real provider against the Gelato relay API and runs real reads.
//
// Environment variables:
//   OASIS_GELATONETWORK_TASK_ID         (required) An existing Gelato relay task ID whose status is read.
//   OASIS_GELATONETWORK_RELAY_URL       (optional) Relay API base URL; default https://api.gelato.digital.
//   OASIS_GELATONETWORK_SPONSOR_API_KEY (optional) Sponsor key; only relay submission (SaveHolon) needs it, reads do not.
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS;

const string Prefix = "OASIS_GELATONETWORK_";
string? Env(string name) => Environment.GetEnvironmentVariable(Prefix + name) is { Length: > 0 } v ? v : null;

if (Env("TASK_ID") == null) { Console.Error.WriteLine($"Missing required environment variable {Prefix}TASK_ID."); return 2; }

var provider = new GelatoNetworkOASIS(Env("SPONSOR_API_KEY") ?? "", Env("RELAY_URL") ?? "https://api.gelato.digital");
var ok = true;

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
await Step("LoadAvatarByProviderKeyAsync (Ethereum conversion rate)", async () => { var r = await provider.LoadAvatarByProviderKeyAsync("0x0000000000000000000000000000000000000000"); return (r.IsError, r.IsError ? r.Message : $"conversion rate {r.Result.MetaData["conversion_rate"]}"); });
await Step("LoadHolonAsync (task status)", async () => { var r = await provider.LoadHolonAsync(Env("TASK_ID")!); return (r.IsError, r.IsError ? r.Message : $"task state {r.Result.MetaData["task_state"]}"); });
await Step("DeActivateProviderAsync", async () => { var r = await provider.DeActivateProviderAsync(); return (r.IsError || provider.IsProviderActivated, r.Message ?? "deactivated"); });

Console.WriteLine(ok ? "All steps succeeded." : "One or more steps failed.");
return ok ? 0 : 1;

// OpenZeppelinDefenderOASIS test harness: activates the real provider against the Defender API.
//
// Environment variables:
//   OASIS_OPENZEPPELINDEFENDER_API_KEY     (required) Defender team API key.
//   OASIS_OPENZEPPELINDEFENDER_API_SECRET  (required) Defender team API secret.
//   OASIS_OPENZEPPELINDEFENDER_BASE_URL    (optional) API base URL; default https://defender-api.openzeppelin.com.
//
// Defender is an operations platform, not a record store: activation (which lists the team's autotasks) is the provider's
// only real read. The harness also checks that the storage reads fail explicitly instead of returning invented data.
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.OpenZeppelinDefenderOASIS;

const string Prefix = "OASIS_OPENZEPPELINDEFENDER_";
string? Env(string name) => Environment.GetEnvironmentVariable(Prefix + name) is { Length: > 0 } v ? v : null;

foreach (var required in new[] { "API_KEY", "API_SECRET" })
    if (Env(required) == null) { Console.Error.WriteLine($"Missing required environment variable {Prefix}{required}."); return 2; }

var provider = new OpenZeppelinDefenderOASIS(Env("API_KEY")!, Env("API_SECRET")!, Env("BASE_URL") ?? "https://defender-api.openzeppelin.com");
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

await Step("ActivateProviderAsync (lists autotasks)", async () => { var r = await provider.ActivateProviderAsync(); return (r.IsError || !provider.IsProviderActivated, r.Message ?? "activated"); });
await Step("LoadAllHolonsAsync reports no record store", async () => { var r = await provider.LoadAllHolonsAsync(); return (!r.IsError || r.Result != null, r.Message ?? ""); });
await Step("DeActivateProviderAsync", async () => { var r = await provider.DeActivateProviderAsync(); return (r.IsError || provider.IsProviderActivated, r.Message ?? "deactivated"); });

Console.WriteLine(ok ? "All steps succeeded." : "One or more steps failed.");
return ok ? 0 : 1;

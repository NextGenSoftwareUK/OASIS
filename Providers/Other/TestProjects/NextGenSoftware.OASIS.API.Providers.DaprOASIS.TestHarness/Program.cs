// DaprOASIS test harness: activates the real provider against a real backend and round-trips a holon (save, load, delete).
// Exit codes: 0 all steps passed, 1 a step failed, 2 a required environment variable is missing.
// Environment variables:
//   OASIS_DAPR_STORE (optional)
//   OASIS_DAPR_GRPC_ENDPOINT (optional)
//   OASIS_DAPR_API_TOKEN (optional)
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.DaprOASIS;

static string E(string name) => Environment.GetEnvironmentVariable(name);
static string O(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

var failures = 0;
void Report(string step, bool ok, string detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}

var provider = new DaprOASIS(O("OASIS_DAPR_STORE") ?? "statestore", O("OASIS_DAPR_GRPC_ENDPOINT"), O("OASIS_DAPR_API_TOKEN"));
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
var holon = new Holon { Id = Guid.NewGuid(), Name = "oasis-harness-" + Guid.NewGuid().ToString("N"), HolonType = HolonType.Holon };
var saved = await provider.SaveHolonAsync(holon);
Report("SaveHolonAsync", !saved.IsError, saved.Message);
var loaded = await provider.LoadHolonAsync(holon.Id);
Report("LoadHolonAsync", !loaded.IsError && loaded.Result != null && loaded.Result.Id == holon.Id, loaded.Message);
var deleted = await provider.DeleteHolonAsync(holon.Id);
Report("DeleteHolonAsync", !deleted.IsError, deleted.Message);
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "DaprOASIS harness: all steps passed." : $"DaprOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

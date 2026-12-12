// NetlifyBlobsOASIS test harness: activates the real provider against a real backend and round-trips a holon (save, load, delete).
// Exit codes: 0 all steps passed, 1 a step failed, 2 a required environment variable is missing.
// Environment variables:
//   OASIS_NETLIFY_SITE_ID (required)
//   OASIS_NETLIFY_ACCESS_TOKEN (required)
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS;

static string E(string name) => Environment.GetEnvironmentVariable(name);
static string O(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OASIS_NETLIFY_SITE_ID"))) { Console.WriteLine("OASIS_NETLIFY_SITE_ID must be set."); return 2; }
if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OASIS_NETLIFY_ACCESS_TOKEN"))) { Console.WriteLine("OASIS_NETLIFY_ACCESS_TOKEN must be set."); return 2; }

var failures = 0;
void Report(string step, bool ok, string detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}

var provider = new NetlifyBlobsOASIS(E("OASIS_NETLIFY_SITE_ID"), E("OASIS_NETLIFY_ACCESS_TOKEN"));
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

Console.WriteLine(failures == 0 ? "NetlifyBlobsOASIS harness: all steps passed." : $"NetlifyBlobsOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

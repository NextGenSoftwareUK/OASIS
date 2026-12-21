// IntelOpenVINOOASIS test harness: activates the real provider against a real backend.
// Exit codes: 0 all steps passed, 1 a step failed, 2 a required environment variable is missing.
// Environment variables:
//   OASIS_OPENVINO_URL (optional)
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.IntelOpenVINOOASIS;

static string E(string name) => Environment.GetEnvironmentVariable(name);
static string O(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

var failures = 0;
void Report(string step, bool ok, string detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}

var provider = new IntelOpenVINOOASIS(O("OASIS_OPENVINO_URL") ?? "http://localhost:8000");
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "IntelOpenVINOOASIS harness: all steps passed." : $"IntelOpenVINOOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

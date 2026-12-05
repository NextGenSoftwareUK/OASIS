// PinataOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_PINATA_JWT (required) - Pinata JWT
//   OASIS_PINATA_GATEWAY_URL - gateway (default https://gateway.pinata.cloud)
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.PinataOASIS;

var missing = new[] { "OASIS_PINATA_JWT" }.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
if (missing.Length > 0)
{
    Console.Error.WriteLine("Missing required environment variable(s): " + string.Join(", ", missing));
    return 2;
}

var failures = 0;
void Report(string step, bool ok, string? detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}
static string Env(string name) => Environment.GetEnvironmentVariable(name)!;


var provider = new PinataOASIS("https://api.pinata.cloud", "", "", Env("OASIS_PINATA_JWT"), Environment.GetEnvironmentVariable("OASIS_PINATA_GATEWAY_URL") ?? "https://gateway.pinata.cloud");
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadAllHolonsAsync();
        Report("LoadAllHolonsAsync lists pinned holons", !r.IsError && r.Result != null, r.IsError ? r.Message : "holons=" + r.Result.Count());
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "PinataOASIS harness: all steps passed." : $"PinataOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

// BiconomyOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_BICONOMY_URL - Biconomy bundler endpoint (default https://bundler.biconomy.io)
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.BiconomyOASIS;

var failures = 0;
void Report(string step, bool ok, string? detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}
static string Env(string name) => Environment.GetEnvironmentVariable(name)!;


var provider = new BiconomyOASIS(Environment.GetEnvironmentVariable("OASIS_BICONOMY_URL") ?? "https://bundler.biconomy.io");
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadHolonAsync(Guid.NewGuid());
        Report("LoadHolonAsync(Guid) reports no record store", r.IsError && r.ErrorCode == "BICONOMYOASIS_NO_RECORD_STORE", r.Message);
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "BiconomyOASIS harness: all steps passed." : $"BiconomyOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

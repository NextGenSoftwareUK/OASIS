// ReservoirOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_RESERVOIR_API_KEY - Reservoir API key (optional; public rate limit without it)
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.ReservoirOASIS;

var failures = 0;
void Report(string step, bool ok, string? detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}
static string Env(string name) => Environment.GetEnvironmentVariable(name)!;


var provider = new ReservoirOASIS(Environment.GetEnvironmentVariable("OASIS_RESERVOIR_API_KEY") ?? "");
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadHolonAsync("0xbc4ca0eda7647a8ab7c2061c2e118a18a936f13d:1");
        Report("LoadHolonAsync reads BAYC #1", !r.IsError && r.Result != null && !string.IsNullOrEmpty(r.Result.MetaData["collection"]?.ToString()), r.IsError ? r.Message : "collection=" + r.Result.MetaData["collection"]);
    }
    {
        var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e10c53e8b96a6E1DbbE");
        Report("LoadAvatarByProviderKeyAsync reads a wallet portfolio", !r.IsError && r.Result != null, r.IsError ? r.Message : "token_count=" + r.Result.MetaData["token_count"]);
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "ReservoirOASIS harness: all steps passed." : $"ReservoirOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

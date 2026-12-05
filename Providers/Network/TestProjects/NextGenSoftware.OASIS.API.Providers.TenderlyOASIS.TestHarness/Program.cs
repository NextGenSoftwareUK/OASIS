// TenderlyOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_TENDERLY_ACCESS_KEY (required) - Tenderly access key
//   OASIS_TENDERLY_ACCOUNT - Tenderly account slug (optional)
//   OASIS_TENDERLY_PROJECT - Tenderly project slug (optional)
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.TenderlyOASIS;

var missing = new[] { "OASIS_TENDERLY_ACCESS_KEY" }.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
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


var provider = new TenderlyOASIS(Env("OASIS_TENDERLY_ACCESS_KEY"), Environment.GetEnvironmentVariable("OASIS_TENDERLY_ACCOUNT") ?? "", Environment.GetEnvironmentVariable("OASIS_TENDERLY_PROJECT") ?? "");
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e10c53e8b96a6E1DbbE");
        Report("LoadAvatarByProviderKeyAsync lists contracts for an address", !r.IsError && r.Result != null, r.IsError ? r.Message : "contract_count=" + r.Result.MetaData["contract_count"]);
    }
    {
        var r = await provider.LoadHolonAsync(Guid.NewGuid());
        Report("LoadHolonAsync(Guid) is honestly unsupported", r.IsError, r.Message);
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "TenderlyOASIS harness: all steps passed." : $"TenderlyOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

// PimlicoOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_PIMLICO_API_KEY (required) - Pimlico API key (required by api.pimlico.io)
//   OASIS_PIMLICO_URL - Pimlico API origin (default https://api.pimlico.io)
//   OASIS_PIMLICO_CHAIN_ID - EVM chain id the bundler serves (default 1)
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.PimlicoOASIS;

var missing = new[] { "OASIS_PIMLICO_API_KEY" }.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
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


var provider = new PimlicoOASIS(Environment.GetEnvironmentVariable("OASIS_PIMLICO_URL") ?? "https://api.pimlico.io", Env("OASIS_PIMLICO_API_KEY"), long.Parse(Environment.GetEnvironmentVariable("OASIS_PIMLICO_CHAIN_ID") ?? "1"));
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadHolonAsync(Guid.NewGuid());
        Report("LoadHolonAsync(Guid) reports no record store", r.IsError && r.ErrorCode == "PIMLICOOASIS_NO_RECORD_STORE", r.Message);
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "PimlicoOASIS harness: all steps passed." : $"PimlicoOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

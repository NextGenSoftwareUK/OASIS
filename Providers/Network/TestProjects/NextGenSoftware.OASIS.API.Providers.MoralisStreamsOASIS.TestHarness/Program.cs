// MoralisStreamsOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_MORALISSTREAMS_API_KEY (required) - Moralis API key
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.MoralisStreamsOASIS;

var missing = new[] { "OASIS_MORALISSTREAMS_API_KEY" }.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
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


var provider = new MoralisStreamsOASIS(Env("OASIS_MORALISSTREAMS_API_KEY"));
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadAvatarByProviderKeyAsync("oasis-harness");
        Report("LoadAvatarByProviderKeyAsync lists the account streams", !r.IsError && r.Result != null && r.Result.MetaData.ContainsKey("stream_count"), r.IsError ? r.Message : "stream_count=" + r.Result.MetaData["stream_count"]);
    }
    {
        var r = await provider.LoadAllHolonsAsync();
        Report("LoadAllHolonsAsync lists streams", !r.IsError && r.Result != null, r.IsError ? r.Message : "streams=" + r.Result.Count());
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "MoralisStreamsOASIS harness: all steps passed." : $"MoralisStreamsOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

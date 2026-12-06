// ENSOffchainOASIS test harness: activates the real provider against its real public endpoint, runs representative
// reads, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed. No keys, no funds.
using NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS;

var failures = 0;
void Report(string step, bool ok, string detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}

var provider = new ENSOffchainOASIS();
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadAvatarByProviderKeyAsync("vitalik.eth");
        Report("LoadAvatarByProviderKeyAsync(vitalik.eth)", !r.IsError, r.Message);
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "ENSOffchainOASIS harness: all steps passed." : $"ENSOffchainOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

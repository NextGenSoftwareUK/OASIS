// ZeroDevOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_ZERODEV_URL - ZeroDev RPC endpoint (default https://rpc.zerodev.app)
//
// Run with the argument "cql" to prove native CQL over ConfigureEvm storage instead. That writes holons to the
// chain (gas is spent, so use a local chain or testnet) and needs ZERODEV_EVM_RPC_URL, ZERODEV_EVM_PRIVATE_KEY,
// ZERODEV_STORAGE_CONTRACT and ZERODEV_CHAIN_ID.
using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using NextGenSoftware.OASIS.Providers.TestSupport;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS;

var failures = 0;
void Report(string step, bool ok, string? detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}

if (args.Contains("cql"))
{
    var names = new[] { "ZERODEV_EVM_RPC_URL", "ZERODEV_EVM_PRIVATE_KEY", "ZERODEV_STORAGE_CONTRACT", "ZERODEV_CHAIN_ID" };
    var values = names.Select(Environment.GetEnvironmentVariable).ToArray();
    if (values.Any(string.IsNullOrWhiteSpace))
    {
        Console.Error.WriteLine("Set " + string.Join(", ", names) + ".");
        return 2;
    }

    var chain = new ZeroDevOASIS().ConfigureEvm(values[0]!, values[1]!, values[2]!, BigInteger.Parse(values[3]!));
    var chainActivated = await chain.ActivateProviderAsync();
    if (chainActivated.IsError) { Console.Error.WriteLine("Activate failed: " + chainActivated.Message); return 1; }
    await NativeStorageCqlConformance.RunAsync(chain, Console.Out, CancellationToken.None);
    await chain.DeActivateProviderAsync();
    return 0;
}

var provider = new ZeroDevOASIS(Environment.GetEnvironmentVariable("OASIS_ZERODEV_URL") ?? "https://rpc.zerodev.app");
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadHolonAsync(Guid.NewGuid());
        Report("LoadHolonAsync(Guid) reports no record store", r.IsError && r.ErrorCode == "ZERODEVOASIS_NO_RECORD_STORE", r.Message);
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "ZeroDevOASIS harness: all steps passed." : $"ZeroDevOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

using System.Security.Cryptography;
using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip against the OasisKv contract on a Flow emulator.
/// Configure with OASIS_FLOW_ACCESS_NODE, OASIS_FLOW_SERVICE_ADDRESS, OASIS_FLOW_SERVICE_KEY and OASIS_FLOW_SDK_BRIDGE
/// (Scripts/CI/chains/flow.sh).
/// </summary>
public static class Program
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for the disposable Flow emulator.");

    public static async Task Main()
    {
        Console.WriteLine("FlowOASIS Test Harness");
        var account = Required("OASIS_FLOW_SERVICE_ADDRESS");
        await LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.FlowOASIS.FlowOASIS(Required("OASIS_FLOW_ACCESS_NODE"), account, account,
            Required("OASIS_FLOW_SERVICE_KEY"), RandomNumberGenerator.GetBytes(32)));
    }
}

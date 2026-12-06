using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.FhenixOASIS.TestHarness;

/// <summary>
/// Runs one real save, load and compare round trip against the OASIS storage contract on a local EVM chain
/// (Scripts/CI/deploy_harness_evm.cjs writes OASIS_LOCAL_EVM_RPC, _PRIVATE_KEY, _CHAIN_ID and _CONTRACT_FhenixOASIS).
/// </summary>
public static class Program
{
    public static async Task<int> Main()
    {
        Console.WriteLine("FhenixOASIS Test Harness");
        if (await LocalChainRoundTrip.RunAsync("FhenixOASIS", (rpc, key, contract, chain) => new global::NextGenSoftware.OASIS.API.Providers.FhenixOASIS.FhenixOASIS(rpc, key, contract, chain)))
            return 0;
        Console.Error.WriteLine("FAIL  configure: set OASIS_LOCAL_EVM_RPC and the other OASIS_LOCAL_EVM_* settings for a local chain.");
        return 1;
    }
}

using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.TestHarnessSupport;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.TestHarness;

/// <summary>
/// Console entry point: with a local EVM chain configured (Scripts/CI/deploy_harness_evm.cjs) it runs one real avatar and holon save
/// and load round trip through the shared Web3CoreOASISBaseProvider that every EVM chain provider builds on.
/// </summary>
public static class Program
{
    public static async Task<int> Main()
    {
        Console.WriteLine("Web3CoreOASIS Test Harness");
        if (await LocalChainRoundTrip.RunAsync("Web3CoreOASIS",
                (rpc, key, contract, chainId) => new Web3CoreOASISBaseProvider(rpc, key, contract, chainId)
                {
                    ProviderName = "Web3CoreOASIS",
                    ProviderType = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(
                        NextGenSoftware.OASIS.API.Core.Enums.ProviderType.Web3CoreOASIS)
                }))
            return 0;
        Console.WriteLine("Set OASIS_LOCAL_EVM_RPC (a local EVM chain with the OASIS storage contract) and try again.");
        return 2;
    }
}

using System;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.CMOSBCOASIS.TestHarness
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("NEXTGEN SOFTWARE COSMOSOASIS TEST HARNESS");

            var rpc = Environment.GetEnvironmentVariable("OASIS_LOCAL_COSMOS_RPC");
            if (string.IsNullOrWhiteSpace(rpc))
            {
                Console.WriteLine("Set OASIS_LOCAL_COSMOS_RPC, _CHAIN, _KEY and _CONTRACT for a local wasmd chain and try again.");
                return;
            }

            await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(
                new global::NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS.CosmosBlockChainOASIS(rpc,
                    Environment.GetEnvironmentVariable("OASIS_LOCAL_COSMOS_CHAIN"), Environment.GetEnvironmentVariable("OASIS_LOCAL_COSMOS_KEY"),
                    Environment.GetEnvironmentVariable("OASIS_LOCAL_COSMOS_CONTRACT"), "wasm", "0.025stake", "stake", 0));
        }
    }
}

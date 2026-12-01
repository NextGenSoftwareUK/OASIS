using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.BerachainOASIS;

namespace NextGenSoftware.OASIS.API.Providers.BerachainOASIS.TestHarness
{
    /// <summary>
    /// Console harness: activates the provider, reports its metadata, deactivates.
    /// Configure with BERACHAINOASIS_&lt;PARAM&gt; environment variables.
    /// </summary>
    public static class BerachainOASISTestHarness
    {
        public static async Task Main()
        {
            if (await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RunAsync("BerachainOASIS",
                    (rpc, key, contract, chain) => new global::NextGenSoftware.OASIS.API.Providers.BerachainOASIS.BerachainOASIS(rpc, key, contract, chain)))
                return;

            Console.WriteLine("BerachainOASIS Test Harness");
            Console.WriteLine(new string('-', 60));

            var provider = BerachainOASISTestFactory.Create();

            Console.WriteLine($"      name    : {provider.ProviderName}");
            Console.WriteLine($"      type    : {provider.ProviderType.Value}");

            var activated = await provider.ActivateProviderAsync();
            Console.WriteLine(activated.IsError
                ? $"FAIL  activate: {activated.Message}"
                : "PASS  activate");

            if (!activated.IsError)
            {
                var deactivated = await provider.DeActivateProviderAsync();
                Console.WriteLine(deactivated.IsError ? $"FAIL  deactivate: {deactivated.Message}" : "PASS  deactivate");
            }
            else
            {
                Console.WriteLine($"\nSet the BERACHAINOASIS_* environment variables and try again.");
            }

            Console.WriteLine(new string('-', 60));
            Console.WriteLine("Done.");
        }
    }
}

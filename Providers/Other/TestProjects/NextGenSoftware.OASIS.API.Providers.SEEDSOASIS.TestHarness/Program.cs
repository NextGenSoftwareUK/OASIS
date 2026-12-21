using NextGenSoftware.OASIS.API.DNA;
using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.SEEDSOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SEEDSOASIS.TestHarness
{
    class Program
    {
        static async Task Main(string[] args)
        {
            var antelopeEndpoint = Environment.GetEnvironmentVariable("OASIS_ANTELOPE_ENDPOINT");

            if (!string.IsNullOrWhiteSpace(antelopeEndpoint))
            {
                // A local Antelope chain with the OASIS contract deployed (Scripts/CI/chains/antelope.sh): one real save and load round trip.
                await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(new global::NextGenSoftware.OASIS.API.Providers.SEEDSOASIS.SEEDSOASIS(new global::NextGenSoftware.OASIS.API.Providers.TelosOASIS.TelosOASIS(antelopeEndpoint, Environment.GetEnvironmentVariable("OASIS_ANTELOPE_ACCOUNT"), Environment.GetEnvironmentVariable("OASIS_ANTELOPE_CHAIN_ID"), Environment.GetEnvironmentVariable("OASIS_ANTELOPE_PRIVATE_KEY"))));
                return;
            }

            Console.WriteLine("🚀 SEEDS OASIS Provider Test Harness");
            Console.WriteLine("=====================================");
            Console.WriteLine();

            try
            {
                // Initialize SEEDS provider
                OASISDNA dna = OASISDNAManager.LoadDNA("OASIS_DNA.Development.json").Result;
                var telos = dna.OASIS.StorageProviders.TelosOASIS;
                var seedsProvider = new SEEDSOASIS(new NextGenSoftware.OASIS.API.Providers.TelosOASIS.TelosOASIS(telos.RpcEndpoint ?? telos.ConnectionString, telos.AccountName, telos.ChainId, telos.AccountPrivateKey));
                
                Console.WriteLine("✅ SEEDS Provider initialized successfully");
                Console.WriteLine($"Provider Name: {seedsProvider.ProviderName}");
                Console.WriteLine($"Provider Description: {seedsProvider.ProviderDescription}");
                Console.WriteLine($"Provider Type: {seedsProvider.ProviderType}");
                Console.WriteLine($"Provider Category: {seedsProvider.ProviderCategory}");
                Console.WriteLine();

                // Test provider activation
                Console.WriteLine("🔄 Activating SEEDS provider...");
                var activationResult = await seedsProvider.ActivateProviderAsync();
                
                if (activationResult.IsError)
                {
                    Console.WriteLine($"❌ Failed to activate SEEDS provider: {activationResult.Message}");
                    return;
                }
                
                Console.WriteLine($"✅ SEEDS provider activated successfully: {activationResult.Message}");
                Console.WriteLine();

                // Test provider deactivation
                Console.WriteLine("🔄 Deactivating SEEDS provider...");
                var deactivationResult = await seedsProvider.DeActivateProviderAsync();
                
                if (deactivationResult.IsError)
                {
                    Console.WriteLine($"❌ Failed to deactivate SEEDS provider: {deactivationResult.Message}");
                    return;
                }
                
                Console.WriteLine($"✅ SEEDS provider deactivated successfully: {deactivationResult.Message}");
                Console.WriteLine();

                Console.WriteLine("🎉 SEEDS OASIS Provider Test Harness completed successfully!");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error in SEEDS Provider Test Harness: {ex.Message}");
                Console.WriteLine($"Stack Trace: {ex.StackTrace}");
            }

            Console.WriteLine();
            Console.WriteLine("Press any key to exit...");
            Console.ReadKey();
        }
    }
}
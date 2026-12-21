using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.ElrondOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ElrondOASIS.TestHarness
{
    class Program
    {
        static async Task Main(string[] args)
        {
            var proxy = Environment.GetEnvironmentVariable("OASIS_MULTIVERSX_PROXY");

            if (!string.IsNullOrWhiteSpace(proxy))
            {
                // The MultiversX chain simulator (Scripts/CI/chains/elrond.sh): fund a fresh key through the simulator, then run one real
                // save and load round trip. Simulator EGLD only; no public network.
                var secretKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
                var address = ElrondOASIS.AddressForSecretKey(secretKey);
                using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(60) })
                {
                    var state = System.Text.Json.JsonSerializer.Serialize(new[] { new { address, balance = "1000000000000000000000", nonce = 0 } });
                    using var funded = await http.PostAsync(proxy.TrimEnd('/') + "/simulator/set-state",
                        new System.Net.Http.StringContent(state, System.Text.Encoding.UTF8, "application/json"));
                    if (!funded.IsSuccessStatusCode)
                    {
                        Console.WriteLine("FAIL  fund: " + await funded.Content.ReadAsStringAsync());
                        return;
                    }
                }

                await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(new ElrondOASIS(proxy,
                    Environment.GetEnvironmentVariable("OASIS_MULTIVERSX_CHAIN_ID")!, secretKey,
                    Environment.GetEnvironmentVariable("OASIS_MULTIVERSX_KUBO")!, System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
                return;
            }

            Console.WriteLine("🚀 Elrond OASIS Provider Test Harness");
            Console.WriteLine("=====================================");
            Console.WriteLine();

            try
            {
                // Initialize Elrond provider
                var elrondProvider = new ElrondOASIS();
                
                Console.WriteLine("✅ Elrond Provider initialized successfully");
                Console.WriteLine($"Provider Name: {elrondProvider.ProviderName}");
                Console.WriteLine($"Provider Description: {elrondProvider.ProviderDescription}");
                Console.WriteLine($"Provider Type: {elrondProvider.ProviderType}");
                Console.WriteLine($"Provider Category: {elrondProvider.ProviderCategory}");
                Console.WriteLine();

                // Test provider activation
                Console.WriteLine("🔄 Activating Elrond provider...");
                var activationResult = await elrondProvider.ActivateProviderAsync();
                
                if (activationResult.IsError)
                {
                    Console.WriteLine($"❌ Failed to activate Elrond provider: {activationResult.Message}");
                    return;
                }
                
                Console.WriteLine($"✅ Elrond provider activated successfully: {activationResult.Message}");
                Console.WriteLine();

                // Test provider deactivation
                Console.WriteLine("🔄 Deactivating Elrond provider...");
                var deactivationResult = await elrondProvider.DeActivateProviderAsync();
                
                if (deactivationResult.IsError)
                {
                    Console.WriteLine($"❌ Failed to deactivate Elrond provider: {deactivationResult.Message}");
                    return;
                }
                
                Console.WriteLine($"✅ Elrond provider deactivated successfully: {deactivationResult.Message}");
                Console.WriteLine();

                Console.WriteLine("🎉 Elrond OASIS Provider Test Harness completed successfully!");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error in Elrond Provider Test Harness: {ex.Message}");
                Console.WriteLine($"Stack Trace: {ex.StackTrace}");
            }

            Console.WriteLine();
            Console.WriteLine("Press any key to exit...");
            Console.ReadKey();
        }
    }
}

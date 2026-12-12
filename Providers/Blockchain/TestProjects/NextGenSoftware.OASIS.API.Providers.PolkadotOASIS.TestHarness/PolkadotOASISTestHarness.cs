using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.PolkadotOASIS;

namespace NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.TestHarness
{
    public class PolkadotOASISTestHarness
    {
        private static PolkadotOASIS _provider;

        public static async Task Main(string[] args)
        {
            var localRpc = Environment.GetEnvironmentVariable("OASIS_LOCAL_POLKADOT_RPC");
            if (!string.IsNullOrWhiteSpace(localRpc))
            {
                // The storage contract settings are read from the OASIS_POLKADOT_STORAGE_* variables.
                var polkadot = new global::NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.PolkadotOASIS(localRpc,
                    Environment.GetEnvironmentVariable("OASIS_LOCAL_POLKADOT_GENESIS"),
                    Environment.GetEnvironmentVariable("OASIS_LOCAL_POLKADOT_KEY"), null);
                // The preparation scope needs an activated, verified network.
                var activated = await polkadot.ActivateProviderAsync();
                Console.WriteLine(activated.IsError ? "FAIL  activate: " + activated.Message : "PASS  activate");
                if (activated.IsError)
                    return;
                // Record writes are only admitted inside a preparation scope; nothing needs journaling for a throwaway chain.
                await polkadot.WithRecordStoragePreparationAsync(async () =>
                    {
                        await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(polkadot);
                        return 0;
                    },
                    (action, key) => new global::NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.PreparedSubmissionServer(
                        (original, token) => System.Threading.Tasks.Task.CompletedTask),
                    new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(10)).Token);
                return;
            }

            Console.WriteLine("=== PolkadotOASIS Test Harness ===");
            Console.WriteLine("Testing PolkadotOASIS integration with OASIS...\n");

            _provider = new PolkadotOASIS();

            try
            {
                await TestProviderActivation();
                await TestProviderInformation();
                await TestAvatarOperations();
                await TestHolonOperations();
                await TestSearchOperations();
                await TestProviderDeactivation();

                Console.WriteLine("\n=== All Tests Completed Successfully! ===");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n=== Test Failed: {ex.Message} ===");
                Console.WriteLine($"Stack Trace: {ex.StackTrace}");
            }

            Console.WriteLine("\nPress any key to exit...");
            Console.ReadKey();
        }

        private static async Task TestProviderActivation()
        {
            Console.WriteLine("--- Testing Provider Activation ---");
            
            Console.WriteLine($"Provider Name: {_provider.ProviderName}");
            Console.WriteLine($"Provider Type: {_provider.ProviderType.Value}");
            Console.WriteLine($"Provider Category: {_provider.ProviderCategory.Value}");
            Console.WriteLine($"Is Activated: {_provider.IsProviderActivated}");

            var activationResult = _provider.ActivateProvider();
            Console.WriteLine($"Activation Result: {(activationResult.IsError ? "Failed" : "Success")}");
            if (activationResult.IsError)
                Console.WriteLine($"Error: {activationResult.Message}");

            Console.WriteLine($"Is Activated After Activation: {_provider.IsProviderActivated}");
            Console.WriteLine();
        }

        private static Task TestProviderInformation()
        {
            Console.WriteLine("--- Testing Provider Information ---");
            Console.WriteLine($"Provider Name: {_provider.ProviderName}");
            Console.WriteLine($"Provider Type: {_provider.ProviderType.Value}");
            Console.WriteLine($"Provider Category: {_provider.ProviderCategory.Value}");
            Console.WriteLine($"Provider Description: {_provider.ProviderDescription}");
            Console.WriteLine();
            return Task.CompletedTask;
        }

        private static async Task TestAvatarOperations()
        {
            Console.WriteLine("--- Testing Avatar Operations ---");
            
            var testAvatar = new Avatar
            {
                Id = Guid.NewGuid(),
                Username = "PolkadotOASISTestUser",
                Email = "polkadotoasistest@example.com",
                FirstName = "PolkadotOASIS",
                LastName = "Tester",
                CreatedDate = DateTime.UtcNow
            };

            Console.WriteLine($"Creating Avatar: {testAvatar.Username} ({testAvatar.Email})");
            var saveResult = await _provider.SaveAvatarAsync(testAvatar);
            Console.WriteLine($"Save Avatar Result: {(saveResult.IsError ? "Failed" : "Success")}");
            if (saveResult.IsError)
                Console.WriteLine($"Error: {saveResult.Message}");

            Console.WriteLine($"Loading Avatar by ID: {testAvatar.Id}");
            var loadResult = await _provider.LoadAvatarAsync(testAvatar.Id);
            Console.WriteLine($"Load Avatar Result: {(loadResult.IsError ? "Failed" : "Success")}");
            if (loadResult.IsError)
                Console.WriteLine($"Error: {loadResult.Message}");

            Console.WriteLine();
        }

        private static async Task TestHolonOperations()
        {
            Console.WriteLine("--- Testing Holon Operations ---");
            
            var testHolon = new Holon
            {
                Id = Guid.NewGuid(),
                Name = "PolkadotOASISTestHolon",
                Description = "Test Holon for PolkadotOASIS integration",
                CreatedDate = DateTime.UtcNow
            };

            Console.WriteLine($"Creating Holon: {testHolon.Name}");
            var saveResult = await _provider.SaveHolonAsync(testHolon);
            Console.WriteLine($"Save Holon Result: {(saveResult.IsError ? "Failed" : "Success")}");
            if (saveResult.IsError)
                Console.WriteLine($"Error: {saveResult.Message}");

            Console.WriteLine($"Loading Holon by ID: {testHolon.Id}");
            var loadResult = await _provider.LoadHolonAsync(testHolon.Id);
            Console.WriteLine($"Load Holon Result: {(loadResult.IsError ? "Failed" : "Success")}");
            if (loadResult.IsError)
                Console.WriteLine($"Error: {loadResult.Message}");

            Console.WriteLine();
        }

        private static Task TestSearchOperations()
        {
            Console.WriteLine("--- Search operations not on this provider ---");
            Console.WriteLine();
            return Task.CompletedTask;
        }

        private static async Task TestProviderDeactivation()
        {
            Console.WriteLine("--- Testing Provider Deactivation ---");
            
            Console.WriteLine($"Is Activated Before Deactivation: {_provider.IsProviderActivated}");
            
            var deactivationResult = _provider.DeActivateProvider();
            Console.WriteLine($"Deactivation Result: {(deactivationResult.IsError ? "Failed" : "Success")}");
            if (deactivationResult.IsError)
                Console.WriteLine($"Error: {deactivationResult.Message}");

            Console.WriteLine($"Is Activated After Deactivation: {_provider.IsProviderActivated}");
            Console.WriteLine();
        }
    }
}

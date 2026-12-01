using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.XRPLOASIS;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects;
using System;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.XRPLOASIS.TestHarness
{
    public class XRPLOASISTestHarness
    {
        private static XRPLOASIS _provider;

        public static async Task Main(string[] args)
        {
            Console.WriteLine("=== XRPLOASIS Test Harness ===");
            Console.WriteLine("Testing XRPLOASIS integration with OASIS...\n");

            var rpc = Environment.GetEnvironmentVariable("XRPLOASIS_RPCENDPOINT");
            _provider = string.IsNullOrWhiteSpace(rpc)
                ? new XRPLOASIS()
                : new XRPLOASIS(rpc, Environment.GetEnvironmentVariable("XRPLOASIS_PRIVATEKEYHEX"),
                    Environment.GetEnvironmentVariable("XRPLOASIS_KUBOAPI"),
                    Convert.FromBase64String(Environment.GetEnvironmentVariable("XRPLOASIS_ENCRYPTIONKEY")));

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
            Console.WriteLine($"Provider Type: {_provider.ProviderType}");
            Console.WriteLine($"Provider Category: {_provider.ProviderCategory}");
            Console.WriteLine($"Is Activated: {_provider.IsProviderActivated}");

            var activationResult = _provider.ActivateProvider();
            Console.WriteLine($"Activation Result: {(activationResult.IsError ? "Failed" : "Success")}");
            if (activationResult.IsError)
                Console.WriteLine($"Error: {activationResult.Message}");

            Console.WriteLine($"Is Activated After Activation: {_provider.IsProviderActivated}");
            Console.WriteLine();
        }

        private static async Task TestProviderInformation()
        {
            Console.WriteLine("--- Testing Provider Information ---");
            Console.WriteLine($"Provider Version: {_provider.GetProviderVersion()}");
            Console.WriteLine($"Provider Type: {_provider.ProviderType.Value}");
            Console.WriteLine($"Provider Category: {_provider.ProviderCategory.Value}");
            Console.WriteLine($"Provider Description: {_provider.ProviderDescription}");
            Console.WriteLine();
        }

        private static async Task TestAvatarOperations()
        {
            Console.WriteLine("--- Testing Avatar Operations ---");
            var testAvatar = new Avatar
            {
                Id = Guid.NewGuid(),
                Username = "XRPLOASISTestUser",
                Email = "xrploasistest@example.com",
                FirstName = "XRPLOASIS",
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
                Name = "XRPLOASISTestHolon",
                Description = "Test Holon for XRPLOASIS integration",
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

        private static async Task TestSearchOperations()
        {
            Console.WriteLine("--- Testing Search Operations ---");
            var searchParams = new SearchParams
            {
                SearchOnlyForCurrentAvatar = false,
                SearchGroups = new List<ISearchGroupBase>
                {
                    new SearchTextGroup { SearchQuery = "test", HolonType = HolonType.Holon, SearchHolons = true }
                }
            };

            Console.WriteLine("Searching with query: 'test'");
            var searchResult = await _provider.SearchAsync(searchParams);
            Console.WriteLine($"Search Result: {(searchResult.IsError ? "Failed" : "Success")}");
            if (searchResult.IsError)
                Console.WriteLine($"Error: {searchResult.Message}");
            else
                Console.WriteLine($"Found {searchResult.Result?.NumberOfResults ?? 0} results");

            Console.WriteLine();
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



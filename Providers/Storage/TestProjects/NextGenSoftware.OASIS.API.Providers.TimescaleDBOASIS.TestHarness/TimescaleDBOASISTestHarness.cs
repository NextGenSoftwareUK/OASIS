using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS;
using NextGenSoftware.OASIS.API.Core.Objects;
using System;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS.TestHarness
{
    public class TimescaleDBOASISTestHarness
    {
        private static TimescaleDBOASIS _provider;

        public static async Task Main(string[] args)
        {
            // record-store write|verify <id>: run either side of a server restart or crash.
            if (args.Length > 0 && args[0] == "record-store")
            {
                await NextGenSoftware.OASIS.API.Providers.RecordStoreTesting.RecordStoreHarness.RunAsync(args, "TIMESCALEDBOASIS_CONNECTIONSTRING", async text =>
                {
                    var store = new NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS.TimescaleDBOASIS(text);
                    var opened = await store.ActivateProviderAsync();
                    if (opened.IsError) throw new System.InvalidOperationException(opened.Message);
                    return store;
                });
                return;
            }

            Console.WriteLine("=== TimescaleDBOASIS Test Harness ===");
            string connStr = Environment.GetEnvironmentVariable("TIMESCALEDB_CONN") ??
                "Host=localhost;Port=5432;Database=oasis;Username=postgres;Password=test";
            Console.WriteLine($"Connection: {connStr}\n");

            _provider = new TimescaleDBOASIS(connStr);

            try
            {
                await TestProviderActivation();
                await TestProviderInformation();
                await TestAvatarOperations();
                await TestHolonOperations();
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
            var result = _provider.ActivateProvider();
            Console.WriteLine($"Activation Result: {(result.IsError ? $"Failed - {result.Message}" : "Success")}");
            Console.WriteLine();
        }

        private static async Task TestProviderInformation()
        {
            Console.WriteLine("--- Testing Provider Information ---");
            Console.WriteLine($"Version: {_provider.GetType().Assembly.GetName().Version}");
            Console.WriteLine($"Type: {_provider.ProviderType.Value}");
            Console.WriteLine($"Category: {_provider.ProviderCategory.Value}");
            Console.WriteLine();
        }

        private static async Task TestAvatarOperations()
        {
            Console.WriteLine("--- Testing Avatar Operations ---");
            var avatar = new Avatar
            {
                Id = Guid.NewGuid(),
                Username = "TimescaleDBOASISTestUser",
                Email = "timescaledboasistest@example.com",
                FirstName = "TimescaleDB",
                LastName = "Tester",
                CreatedDate = DateTime.UtcNow
            };
            Console.WriteLine($"Saving Avatar: {avatar.Username}");
            var saveResult = await _provider.SaveAvatarAsync(avatar);
            Console.WriteLine($"Save Result: {(saveResult.IsError ? $"Failed - {saveResult.Message}" : "Success")}");
            Console.WriteLine($"Loading Avatar by ID: {avatar.Id}");
            var loadResult = await _provider.LoadAvatarAsync(avatar.Id);
            Console.WriteLine($"Load Result: {(loadResult.IsError ? $"Failed - {loadResult.Message}" : "Success")}");
            Console.WriteLine();
        }

        private static async Task TestHolonOperations()
        {
            Console.WriteLine("--- Testing Holon Operations ---");
            var holon = new Holon
            {
                Id = Guid.NewGuid(),
                Name = "TimescaleDBOASISTestHolon",
                Description = "Test Holon for TimescaleDBOASIS",
                CreatedDate = DateTime.UtcNow
            };
            Console.WriteLine($"Saving Holon: {holon.Name}");
            var saveResult = await _provider.SaveHolonAsync(holon);
            Console.WriteLine($"Save Result: {(saveResult.IsError ? $"Failed - {saveResult.Message}" : "Success")}");
            Console.WriteLine($"Loading Holon by ID: {holon.Id}");
            var loadResult = await _provider.LoadHolonAsync(holon.Id);
            Console.WriteLine($"Load Result: {(loadResult.IsError ? $"Failed - {loadResult.Message}" : "Success")}");
            Console.WriteLine();
        }

        private static async Task TestProviderDeactivation()
        {
            Console.WriteLine("--- Testing Provider Deactivation ---");
            var result = _provider.DeActivateProvider();
            Console.WriteLine($"Deactivation Result: {(result.IsError ? $"Failed - {result.Message}" : "Success")}");
            Console.WriteLine();
        }
    }
}

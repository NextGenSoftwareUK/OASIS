using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.LanceDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.TestHarness
{
    public class LanceDBOASISTestHarness
    {
        private static LanceDBOASIS _provider = null!;

        public static async Task Main(string[] args)
        {
            // A local database through the official LanceDB SDK: one real save, load and compare round trip.
            var databaseDirectory = Environment.GetEnvironmentVariable("LANCEDBOASIS_DATABASEDIRECTORY");
            if (!string.IsNullOrWhiteSpace(databaseDirectory))
            {
                Console.WriteLine("LanceDBOASIS Test Harness - local SDK database");
                await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(new LanceDBOASIS(databaseDirectory));
                return;
            }

            var connStr = Environment.GetEnvironmentVariable("LANCEDB_URL") ?? "https://db.lancedb.com";
            Console.WriteLine($"LanceDBOASIS Test Harness - {connStr}");
            _provider = new LanceDBOASIS(connStr, Environment.GetEnvironmentVariable("LANCEDB_API_KEY") ?? "APIKEY", Environment.GetEnvironmentVariable("LANCEDB_PROJECT") ?? "oasis");

            await TestProviderActivation();
            await TestProviderInformation();
            await TestAvatarOperations();
            await TestHolonOperations();
            await TestProviderDeactivation();

            Console.WriteLine("\nAll tests complete. Press any key to exit.");
            Console.ReadKey();
        }

        private static async Task TestProviderActivation()
        {
            Console.WriteLine("\n--- Testing Provider Activation ---");
            var result = await _provider.ActivateProviderAsync();
            Console.WriteLine(result.IsError ? $"FAIL: {result.Message}" : "PASS: Provider activated.");
        }

        private static async Task TestProviderInformation()
        {
            Console.WriteLine("\n--- Testing Provider Information ---");
            Console.WriteLine($"Provider Name: {_provider.ProviderName}");
            Console.WriteLine($"Provider Version: {_provider.GetType().Assembly.GetName().Version}");
            await Task.CompletedTask;
        }

        private static async Task TestAvatarOperations()
        {
            Console.WriteLine("\n--- Testing Avatar Operations ---");
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "lancedb-harness-user", Email = "lancedb-harness@test.com" };
            var saveResult = await _provider.SaveAvatarAsync(avatar);
            Console.WriteLine(saveResult.IsError ? $"FAIL Save: {saveResult.Message}" : "PASS Save");
            var loadResult = await _provider.LoadAvatarAsync(avatar.Id);
            Console.WriteLine(loadResult.IsError ? $"FAIL Load: {loadResult.Message}" : "PASS Load");
            var deleteResult = await _provider.DeleteAvatarAsync(avatar.Id, softDelete: true);
            Console.WriteLine(deleteResult.IsError ? $"FAIL Delete: {deleteResult.Message}" : "PASS Delete");
        }

        private static async Task TestHolonOperations()
        {
            Console.WriteLine("\n--- Testing Holon Operations ---");
            var holon = new Holon { Id = Guid.NewGuid(), Name = "LanceDB Harness Holon" };
            var saveResult = await _provider.SaveHolonAsync(holon);
            Console.WriteLine(saveResult.IsError ? $"FAIL Save: {saveResult.Message}" : "PASS Save");
            var loadResult = await _provider.LoadHolonAsync(holon.Id);
            Console.WriteLine(loadResult.IsError ? $"FAIL Load: {loadResult.Message}" : "PASS Load");
            var deleteResult = await _provider.DeleteHolonAsync(holon.Id);
            Console.WriteLine(deleteResult.IsError ? $"FAIL Delete: {deleteResult.Message}" : "PASS Delete");
        }

        private static async Task TestProviderDeactivation()
        {
            Console.WriteLine("\n--- Testing Provider Deactivation ---");
            var result = await _provider.DeActivateProviderAsync();
            Console.WriteLine(result.IsError ? $"FAIL: {result.Message}" : "PASS: Provider deactivated.");
        }
    }
}

using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.ChromaOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ChromaOASIS.TestHarness
{
    public class ChromaOASISTestHarness
    {
        private static ChromaOASIS _provider = null!;

        public static async Task Main(string[] args)
        {
            var connStr = Environment.GetEnvironmentVariable("CHROMA_URL") ?? "http://localhost:8000";
            Console.WriteLine($"ChromaOASIS Test Harness - {connStr}");
            _provider = new ChromaOASIS(connStr);

            await TestProviderActivation();
            await TestProviderInformation();
            await TestAvatarOperations();
            await TestHolonOperations();
            await TestCqlContentQuery();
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
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "chroma-harness-user", Email = "chroma-harness@test.com" };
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
            var holon = new Holon { Id = Guid.NewGuid(), Name = "Chroma Harness Holon" };
            var saveResult = await _provider.SaveHolonAsync(holon);
            Console.WriteLine(saveResult.IsError ? $"FAIL Save: {saveResult.Message}" : "PASS Save");
            var loadResult = await _provider.LoadHolonAsync(holon.Id);
            Console.WriteLine(loadResult.IsError ? $"FAIL Load: {loadResult.Message}" : "PASS Load");
            var deleteResult = await _provider.DeleteHolonAsync(holon.Id);
            Console.WriteLine(deleteResult.IsError ? $"FAIL Delete: {deleteResult.Message}" : "PASS Delete");
        }

        private static async Task TestCqlContentQuery()
        {
            Console.WriteLine("\n--- Testing CQL Content Query ---");
            var holon = new Holon { Id = Guid.NewGuid(), Name = "chroma-harness-" + Guid.NewGuid().ToString("N"), CreatedByAvatarId = Guid.NewGuid() };
            var saveResult = await _provider.SaveHolonAsync(holon);
            if (saveResult.IsError) { Console.WriteLine($"FAIL Save: {saveResult.Message}"); return; }
            var catalogue = CosmicQueryReadAccess.AuthoritativeRecords(holon.CreatedByAvatarId, ProviderType.ChromaOASIS, new[] { holon.Id });
            var scoped = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.ChromaOASIS).Result).WithReadAccess(catalogue.Result);
            var holonName = holon.Name;
            var planned = CosmicQueryPlanner.Plan(scoped.Result.Where(h => h.Name == holonName).Result, ProviderType.ChromaOASIS,
                new[] { new CosmicQueryTarget(ProviderType.ChromaOASIS, _provider.QueryCapabilities) });
            var queried = planned.IsError ? null : await _provider.ExecuteCosmicQueryAsync(planned.Result);
            Console.WriteLine(queried != null && !queried.IsError && queried.Result.Count == 1 && queried.Result[0].Id == holon.Id
                ? "PASS CQL name filter" : $"FAIL CQL: {(queried == null ? planned.Message : queried.Message)}");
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

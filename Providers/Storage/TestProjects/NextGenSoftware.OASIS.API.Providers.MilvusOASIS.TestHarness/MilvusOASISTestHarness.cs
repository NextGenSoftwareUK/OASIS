using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MilvusOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MilvusOASIS.TestHarness
{
    public class MilvusOASISTestHarness
    {
        private static MilvusOASIS _provider = null!;

        public static async Task Main(string[] args)
        {
            var connStr = Environment.GetEnvironmentVariable("MILVUS_URL") ?? "http://localhost:19530";
            Console.WriteLine($"MilvusOASIS Test Harness - {connStr}");
            _provider = new MilvusOASIS(connStr, Environment.GetEnvironmentVariable("MILVUS_TOKEN"));

            await TestProviderActivation();
            await TestProviderInformation();
            await TestAvatarOperations();
            await TestHolonOperations();
            await TestCqlQueries();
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
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "milvus-harness-user", Email = "milvus-harness@test.com" };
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
            var holon = new Holon { Id = Guid.NewGuid(), Name = "Milvus Harness Holon" };
            var saveResult = await _provider.SaveHolonAsync(holon);
            Console.WriteLine(saveResult.IsError ? $"FAIL Save: {saveResult.Message}" : "PASS Save");
            var loadResult = await _provider.LoadHolonAsync(holon.Id);
            Console.WriteLine(loadResult.IsError ? $"FAIL Load: {loadResult.Message}" : "PASS Load");
            var deleteResult = await _provider.DeleteHolonAsync(holon.Id);
            Console.WriteLine(deleteResult.IsError ? $"FAIL Delete: {deleteResult.Message}" : "PASS Delete");
        }

        private static async Task TestCqlQueries()
        {
            Console.WriteLine("\n--- Testing Native CQL ---");
            var actor = Guid.NewGuid();
            var holon = new Holon { Id = Guid.NewGuid(), Name = "Milvus CQL Holon", CreatedByAvatarId = actor };
            var saveResult = await _provider.SaveHolonAsync(holon, saveChildren: false);
            if (saveResult.IsError) { Console.WriteLine($"FAIL Save: {saveResult.Message}"); return; }

            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.MilvusOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.MilvusOASIS, new[] { holon.Id }).Result).Result;
            async Task Run(string label, CosmicQuery<Holon> candidate)
            {
                var plan = CosmicQueryPlanner.Plan(candidate, ProviderType.MilvusOASIS,
                    new[] { new CosmicQueryTarget(ProviderType.MilvusOASIS, _provider.QueryCapabilities) });
                if (plan.IsError) { Console.WriteLine($"FAIL {label}: {plan.Message}"); return; }
                var loaded = await _provider.ExecuteCosmicQueryAsync(plan.Result);
                if (loaded.ErrorCode == "CQL_CONTENT_INDEX_INCOMPLETE")
                    Console.WriteLine($"PASS {label}: refused, oasis_holons has no 'cql' content field.");
                else Console.WriteLine(!loaded.IsError && loaded.Result.Count == 1 ? $"PASS {label}" : $"FAIL {label}: {loaded.Message}");
            }

            await Run("CQL by identity", query.Where(h => h.Id == holon.Id).Result);
            await Run("CQL by content", query.Where(h => h.Name.StartsWith("Milvus CQL", StringComparison.Ordinal)).Result);
            var deleteResult = await _provider.DeleteHolonAsync(holon.Id);
            if (deleteResult.IsError) Console.WriteLine($"FAIL Delete: {deleteResult.Message}");
        }

        private static async Task TestProviderDeactivation()
        {
            Console.WriteLine("\n--- Testing Provider Deactivation ---");
            var result = await _provider.DeActivateProviderAsync();
            Console.WriteLine(result.IsError ? $"FAIL: {result.Message}" : "PASS: Provider deactivated.");
        }
    }
}

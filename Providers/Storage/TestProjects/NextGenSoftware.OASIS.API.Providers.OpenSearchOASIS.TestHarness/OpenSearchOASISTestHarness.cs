using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS;

namespace NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS.TestHarness
{
    public class OpenSearchOASISTestHarness
    {
        private static OpenSearchOASIS _provider = null!;

        public static async Task Main(string[] args)
        {
            var connStr = Environment.GetEnvironmentVariable("OPENSEARCH_URL") ?? "http://localhost:9200";
            Console.WriteLine($"OpenSearchOASIS Test Harness — {connStr}");
            _provider = new OpenSearchOASIS(connStr);

            await TestProviderActivation();
            await TestProviderInformation();
            await TestAvatarOperations();
            await TestHolonOperations();
            await TestCqlMetadata();
            await TestProviderDeactivation();

            Console.WriteLine("\nAll tests complete. Press any key to exit.");
            Console.ReadKey();
        }

        private static async Task TestProviderActivation()
        {
            Console.WriteLine("\n--- Testing Provider Activation ---");
            var result = await _provider.ActivateProviderAsync();
            Console.WriteLine(result.IsError ? $"FAIL: {result.Message}" : $"PASS: Provider activated.");
        }

        private static async Task TestProviderInformation()
        {
            Console.WriteLine("\n--- Testing Provider Information ---");
            Console.WriteLine($"Provider Name: {_provider.ProviderName}");
            Console.WriteLine($"Provider Version: {_provider.GetProviderVersion()}");
        }

        private static async Task TestCqlMetadata()
        {
            var actor = Guid.NewGuid();
            var tagged = new Holon { Id = Guid.NewGuid(), Name = "cql harness", CreatedByAvatarId = actor, IsNewHolon = true,
                MetaData = new() { ["rank"] = 7L } };
            var savedTagged = await _provider.SaveHolonAsync(tagged);
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.OpenSearchOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.OpenSearchOASIS, new[] { tagged.Id }).Result).Result
                .Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 7).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.OpenSearchOASIS,
                new[] { new CosmicQueryTarget(ProviderType.OpenSearchOASIS, _provider.QueryCapabilities) });
            var found = plan.IsError ? null : await _provider.ExecuteCosmicQueryAsync(plan.Result);
            Console.WriteLine(savedTagged.IsError || found == null || found.IsError || found.Result.Count != 1
                ? $"FAIL  CQL metadata filter: {savedTagged.Message} {plan.Message} {found?.Message}" : "PASS  CQL metadata filter");
            await _provider.DeleteHolonAsync(tagged.Id);
        }

        private static async Task TestAvatarOperations()
        {
            Console.WriteLine("\n--- Testing Avatar Operations ---");
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "opensearch-harness-user", Email = "opensearch-harness@test.com" };
            var saveResult = await _provider.SaveAvatarAsync(avatar);
            Console.WriteLine(saveResult.IsError ? $"FAIL Save: {saveResult.Message}" : $"PASS Save");
            var loadResult = await _provider.LoadAvatarAsync(avatar.Id);
            Console.WriteLine(loadResult.IsError ? $"FAIL Load: {loadResult.Message}" : $"PASS Load");
            var deleteResult = await _provider.DeleteAvatarAsync(avatar.Id, softDelete: true);
            Console.WriteLine(deleteResult.IsError ? $"FAIL Delete: {deleteResult.Message}" : $"PASS Delete");
        }

        private static async Task TestHolonOperations()
        {
            Console.WriteLine("\n--- Testing Holon Operations ---");
            var holon = new Holon { Id = Guid.NewGuid(), Name = "OpenSearch Harness Holon" };
            var saveResult = await _provider.SaveHolonAsync(holon);
            Console.WriteLine(saveResult.IsError ? $"FAIL Save: {saveResult.Message}" : $"PASS Save");
            var loadResult = await _provider.LoadHolonAsync(holon.Id);
            Console.WriteLine(loadResult.IsError ? $"FAIL Load: {loadResult.Message}" : $"PASS Load");
            var deleteResult = await _provider.DeleteHolonAsync(holon.Id);
            Console.WriteLine(deleteResult.IsError ? $"FAIL Delete: {deleteResult.Message}" : $"PASS Delete");
        }

        private static async Task TestProviderDeactivation()
        {
            Console.WriteLine("\n--- Testing Provider Deactivation ---");
            var result = await _provider.DeActivateProviderAsync();
            Console.WriteLine(result.IsError ? $"FAIL: {result.Message}" : $"PASS: Provider deactivated.");
        }
    }
}

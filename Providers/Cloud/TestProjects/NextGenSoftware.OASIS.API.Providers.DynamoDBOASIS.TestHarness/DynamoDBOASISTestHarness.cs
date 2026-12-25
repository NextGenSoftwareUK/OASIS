using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using System;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.TestHarness
{
    public class DynamoDBOASISTestHarness
    {
        private static DynamoDBOASIS _provider;

        public static async Task Main(string[] args)
        {
            Console.WriteLine("=== DynamoDBOASIS Test Harness ===");
            string accessKey = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID") ?? "test-key";
            string secretKey = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY") ?? "test-secret";
            string region = Environment.GetEnvironmentVariable("AWS_REGION") ?? "us-east-1";
            string? serviceUrl = Environment.GetEnvironmentVariable("DYNAMODB_SERVICE_URL");
            Console.WriteLine($"Region: {region}  ServiceURL: {serviceUrl ?? "default AWS endpoint"}\n");

            _provider = new DynamoDBOASIS(accessKey, secretKey, region, serviceUrl);

            try
            {
                await TestProviderActivation();
                await TestProviderInformation();
                await TestAvatarOperations();
                await TestHolonOperations();
                await TestCqlMetadata();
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

        private static async Task TestCqlMetadata()
        {
            Console.WriteLine("--- Testing CQL Metadata Filters ---");
            var actor = Guid.NewGuid();
            var holon = new Holon { Id = Guid.NewGuid(), Name = "cql harness", CreatedByAvatarId = actor, IsNewHolon = true,
                MetaData = new() { ["rank"] = 7L } };
            var saved = await _provider.SaveHolonAsync(holon, saveChildren: false);
            if (saved.IsError) throw new Exception(saved.Message);
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.DynamoDBOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.DynamoDBOASIS, new[] { holon.Id }).Result).Result
                .Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 7).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.DynamoDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.DynamoDBOASIS, _provider.QueryCapabilities) });
            if (plan.IsError) throw new Exception(plan.Message);
            var found = await _provider.ExecuteCosmicQueryAsync(plan.Result);
            if (found.IsError || found.Result.Count != 1) throw new Exception(found.Message ?? "The saved holon was not selected.");
            Console.WriteLine("rank >= 7 selected the saved holon");
            await _provider.DeleteHolonAsync(holon.Id);
            Console.WriteLine();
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
                Username = "DynamoDBOASISTestUser",
                Email = "dynamodboasistest@example.com",
                FirstName = "DynamoDB",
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
                Name = "DynamoDBOASISTestHolon",
                Description = "Test Holon for DynamoDBOASIS",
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

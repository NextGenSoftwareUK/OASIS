using Microsoft.Azure.Cosmos;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS.IntegrationTests;

/// <summary>Phase 2b: Cosmos DB CQL string operators, NOT, typed string/boolean metadata and identity
/// ordering run natively against the disposable CI emulator.</summary>
[TestClass, DoNotParallelize]
public class CosmosCqlBreadthNativeTests
{
    // Public emulator-only key documented by Microsoft; never a hosted-account credential.
    private const string EmulatorKey = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";

    [TestMethod]
    public async Task StringOperatorsNotAndTypedMetadataAreNative()
    {
        if (Environment.GetEnvironmentVariable("OASIS_COSMOS_CQL_BREADTH") != "1") Assert.Inconclusive("Disposable CI Cosmos emulator required.");
        var databaseName = "oasis-cql-breadth-" + Guid.NewGuid().ToString("N");
        var provider = new AzureCosmosDBOASIS(new Uri("https://127.0.0.1:8081"), EmulatorKey, databaseName,
            new List<string> { "avatarItems", "avatarDetailItems", "holonItems" });
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        var actor = Guid.NewGuid();
        var names = new[] { "Apple", "Banana", "Cherry", "apple", "Damson" };
        var ids = new Guid[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            ids[index] = Guid.NewGuid();
            var metadata = new Dictionary<string, object> { ["tag"] = "t" + index, ["ripe"] = index % 2 == 0 };
            var saved = await provider.SaveHolonAsync(new Holon { Id = ids[index], Name = names[index],
                Description = index == 2 ? null! : "fruit " + index, MetaData = metadata, CreatedByAvatarId = actor, IsNewHolon = true }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.AzureCosmosDBOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.AzureCosmosDBOASIS, ids).Result).Result;
        async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected)
        {
            Assert.IsFalse(query.IsError, query.Message);
            var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.AzureCosmosDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.AzureCosmosDBOASIS, AzureCosmosDBOASIS.CqlCapabilities) });
            Assert.IsFalse(planned.IsError, planned.Message);
            var loaded = await provider.ExecuteCosmicQueryAsync(planned.Result);
            Assert.IsFalse(loaded.IsError, loaded.ErrorCode + " " + loaded.Message + loaded.Exception);
            var actual = loaded.Result.Select(holon => holon.Name).ToArray();
            CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual));
        }

        await Set(Query().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)), "Apple");
        await Set(Query().Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)), "Banana");
        await Set(Query().Where(h => h.Description.Contains("uit 1", StringComparison.Ordinal)), "Banana");
        await Set(Query().Where(h => !h.Description.Contains("fruit", StringComparison.Ordinal)), "Cherry");
        await Set(Query().Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "tag").StartsWith("t1", StringComparison.Ordinal)), "Banana");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple", "Cherry", "Damson");
        var firstId = ids[0];
        await Set(Query().Where(h => h.Id != firstId), "Banana", "Cherry", "apple", "Damson");
        await provider.DeActivateProviderAsync();
    }

    [TestMethod]
    public async Task VirtualMappingUsesNativeDocumentIdentityAndProjection()
    {
        if (Environment.GetEnvironmentVariable("OASIS_COSMOS_CQL_BREADTH") != "1")
            throw new InvalidOperationException("The disposable Cosmos emulator is required.");

        var endpoint = new Uri("https://127.0.0.1:8081");
        var sourceDatabase = "oasis-native-source-" + Guid.NewGuid().ToString("N");
        using var fixture = new CosmosClient(endpoint.AbsoluteUri, EmulatorKey, new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway,
            HttpClientFactory = () => new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
            })
        });
        Database database = await fixture.CreateDatabaseAsync(sourceDatabase);
        try
        {
            Container items = await database.CreateContainerAsync("inventory", "/id");
            await items.CreateItemAsync(new { id = "a", name = "Tea", available = true }, new PartitionKey("a"));
            await items.CreateItemAsync(new { id = "b", name = "Coffee", available = false }, new PartitionKey("b"));
            await items.CreateItemAsync(new { id = "c", name = "Coffee", available = true }, new PartitionKey("c"));

            var provider = new AzureCosmosDBOASIS(endpoint, EmulatorKey, "oasis-unused-target",
                new List<string> { "avatarItems", "avatarDetailItems", "holonItems" })
            {
                NativeImportDatabaseName = sourceDatabase,
                NativeImportContainers = "inventory"
            };

            try
            {
                INativeDataQueryProvider reader = provider;
                var page = await reader.ReadNativeRecordsAsync("inventory", null!, 3);
                Assert.IsFalse(page.IsError, page.Message);
                var matching = await reader.QueryNativeRecordsAsync("inventory",
                    new[] { new KeyValuePair<string, object>("name", "Coffee"), new KeyValuePair<string, object>("available", true) },
                    new[] { "name" }, 1);
                Assert.IsFalse(matching.IsError, matching.Message);
                var row = matching.Result.Single();
                Assert.AreEqual(page.Result.Records.Single(record => record.NativeKey == "c").NativeKey, row.NativeKey);
                Assert.AreEqual("Coffee", row.Fields.Single().Value);

                using var unchanged = await items.ReadItemStreamAsync("c", new PartitionKey("c"));
                unchanged.EnsureSuccessStatusCode();
                using var saved = await System.Text.Json.JsonDocument.ParseAsync(unchanged.Content);
                Assert.IsTrue(saved.RootElement.GetProperty("available").GetBoolean());
            }
            finally
            {
                await provider.DeActivateProviderAsync();
            }
        }
        finally
        {
            await database.DeleteAsync();
        }
    }
}

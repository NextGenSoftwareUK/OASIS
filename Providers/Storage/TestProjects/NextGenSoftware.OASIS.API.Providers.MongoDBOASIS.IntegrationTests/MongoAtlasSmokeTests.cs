using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

/// <summary>A deliberately tiny read check against a real Atlas shared tier, which refuses
/// commands that local and CI replica sets allow. It issues three bounded reads against
/// one fixed, dedicated database and writes no records.</summary>
[TestClass]
public class MongoAtlasSmokeTests
{
    private const string Database = "oasis_ci_smoke";

    [TestMethod]
    public async Task AtlasAcceptsTheOrdinaryCqlReadPaths()
    {
        var connection = Environment.GetEnvironmentVariable("OASIS_ATLAS_SMOKE_URI");
        if (string.IsNullOrWhiteSpace(connection))
            Assert.Inconclusive("OASIS_ATLAS_SMOKE_URI is not set; the Atlas smoke test did not run.");

        var provider = new MongoDBOASIS(connection, Database);
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, "Activation failed against the smoke database.");

            var source = CosmicQuery<Holon>.Create().Take(3);
            Assert.IsFalse(source.IsError, source.Message);
            var target = new CosmicQueryTarget(ProviderType.MongoDBOASIS, MongoDBOASIS.CqlCapabilities);

            // Row read; this is also the MongoDB leg of a federated query.
            var rowPlan = CosmicQueryPlanner.Plan(source.Result, ProviderType.MongoDBOASIS, new[] { target });
            Assert.IsFalse(rowPlan.IsError, rowPlan.Message);
            var rows = await provider.ExecuteCosmicQueryAsync(rowPlan.Result);
            Assert.IsFalse(rows.IsError, $"Rows: {rows.ErrorCode} {rows.Exception?.GetType().Name}");

            var count = CosmicQuery<Holon>.Create().LongCount();
            Assert.IsFalse(count.IsError, count.Message);
            var countPlan = CosmicScalarPlanner.Plan(count.Result, ProviderType.MongoDBOASIS, new[]
            {
                new CosmicScalarTarget(ProviderType.MongoDBOASIS, MongoDBOASIS.CqlCapabilities, MongoDBOASIS.CqlScalarCapabilities)
            });
            Assert.IsFalse(countPlan.IsError, countPlan.Message);
            var counted = await provider.ExecuteCosmicScalarAsync(countPlan.Result);
            Assert.IsFalse(counted.IsError, $"Count: {counted.ErrorCode} {counted.Exception?.GetType().Name}");

            // Captured holon collection read.
            var collection = await provider.LoadHolonsByMetaDataAsync("COSMIC.Smoke", "none", loadChildren: false);
            Assert.IsFalse(collection.IsError, $"Collection: {collection.ErrorCode} {collection.Exception?.GetType().Name}");
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }
}

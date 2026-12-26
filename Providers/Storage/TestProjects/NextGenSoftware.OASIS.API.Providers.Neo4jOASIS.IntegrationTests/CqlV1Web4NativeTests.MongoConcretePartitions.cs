using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [TestMethod]
    public Task NativeMongoConcretePartitionsPreserveGlobalIdentityAndBaseQueries()
        => RunGroupedDistinctNativeFixture("MongoDBOASIS", false,
            nativeJourneySuffix: "-concrete-partitions-native.json", nativeSourceJourney: VerifyMongoConcretePartitionsAsync);

    private static Task<NativeFixtureJourneyProof> VerifyMongoConcretePartitionsAsync(IOASISStorageProvider provider,
        string work, string database, MongoClient? client, Dictionary<string, long> timings, List<Guid> owned)
    {
        Assert.IsNotNull(client);
        return VerifyConcretePartitions(provider, owned, timings, (model, expectedLocators, textId, flagId) =>
            AssertMongoConcretePhysicalCheckpointAsync(client!, database,
                model.ConcreteTypeHierarchies.Single().Manifest, textId, flagId,
                expectedLocators == 2 ? new[] { textId, flagId } : new[] { flagId }));
    }

    private static async Task<bool> AssertMongoConcretePhysicalCheckpointAsync(MongoClient client, string database,
        CosmicConcreteTypeManifest manifest, Guid textId, Guid flagId, IReadOnlyCollection<Guid> expected)
    {
        const string prefix = "cosmic_distinct_";
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.IsTrue(database.StartsWith(prefix, StringComparison.Ordinal)
            && Guid.TryParseExact(database[prefix.Length..], "N", out _), "The checkpoint requires the fixture-owned database.");
        Assert.AreEqual("oasisRecoveryRs", client.Settings.ReplicaSetName);
        var server = client.Settings.Servers.Single();
        Assert.AreEqual("127.0.0.1", server.Host);
        Assert.AreEqual(global::NextGenSoftware.OASIS.TestSupport.NativeMongoEndpoint.Port, server.Port);
        var options = new FindOptions { MaxTime = TimeSpan.FromSeconds(3) };
        var native = client.GetDatabase(database);
        var ids = new BsonArray { textId.ToString("D"), flagId.ToString("D") };
        var selected = new BsonDocument("HolonId", new BsonDocument("$in", ids));
        var locators = await native.GetCollection<BsonDocument>("Holon").Find(selected, options).Limit(3).ToListAsync();
        CollectionAssert.AreEquivalent(expected.ToArray(), locators.Select(row => Guid.Parse(row["HolonId"].AsString)).ToArray());
        foreach (var locator in locators)
        {
            Assert.IsFalse(locator.Contains("Name"), "A global locator must not retain business payload.");
            Assert.IsTrue(locator["MetaData"].IsBsonDocument);
            CollectionAssert.AreEqual(new[] { CosmicConcreteTypeRoute.MetadataKey }, locator["MetaData"].AsBsonDocument.Names.ToArray());
        }

        var payloads = new List<Guid>();
        foreach (var partition in manifest.Partitions)
        {
            var rows = await native.GetCollection<BsonDocument>(partition.Name).Find(selected, options).Limit(3).ToListAsync();
            foreach (var row in rows)
            {
                var id = Guid.Parse(row["HolonId"].AsString);
                var locator = locators.Single(current => current["HolonId"] == row["HolonId"]);
                Assert.AreEqual(locator["_id"], row["_id"]);
                Assert.AreEqual(locator["ProviderRevisionId"], row["ProviderRevisionId"]);
                Assert.IsTrue(row["Name"].IsString);
                Assert.AreEqual(partition.DiscriminatorValue, row["MetaData"][manifest.DiscriminatorMetadataKey].AsString);
                payloads.Add(id);
            }
        }
        CollectionAssert.AreEquivalent(expected.ToArray(), payloads.ToArray());
        return true;
    }
}

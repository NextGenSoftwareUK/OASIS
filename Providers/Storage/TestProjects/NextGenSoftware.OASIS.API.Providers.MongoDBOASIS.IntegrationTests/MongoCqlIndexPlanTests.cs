using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

/// <summary>Runs CQL on a real MongoDB with the profiler on. Every query must be answered from an index: no collection
/// scan, and the documents examined must follow the matches, not the size of the collection.</summary>
[TestClass]
public sealed class MongoCqlIndexPlanTests
{
    private const string DatabaseName = "oasis_cql_index_test";
    private const int Noise = 500;

    [TestMethod]
    public async Task CqlQueriesExamineOnlyTheDocumentsTheyNeed()
    {
        var connection = Environment.GetEnvironmentVariable("OASIS_MONGO_CONFORMANCE_URI");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connection), "Set OASIS_MONGO_CONFORMANCE_URI to a local MongoDB replica set.");
        Assert.IsTrue(MongoClientSettings.FromConnectionString(connection).Servers.All(server => server.Host is "127.0.0.1" or "localhost"),
            "This test drops its database and only runs against a loopback MongoDB.");
        var client = new MongoClient(connection);
        await client.DropDatabaseAsync(DatabaseName);
        var database = client.GetDatabase(DatabaseName);
        var provider = new MongoDBOASIS(connection!, DatabaseName);
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, active.Message);
            var owner = Guid.NewGuid();
            async Task<Holon> Save(Holon holon)
            {
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
                return holon;
            }
            for (var index = 0; index < Noise; index++)
                await Save(new Holon { Id = Guid.NewGuid(), Name = "noise", ParentHolonId = Guid.NewGuid(), CreatedByAvatarId = Guid.NewGuid() });
            var parent = await Save(new Holon { Id = Guid.NewGuid(), Name = "parent", HolonType = HolonType.Mission, CreatedByAvatarId = owner });
            var child = await Save(new Holon { Id = Guid.NewGuid(), Name = "child", HolonType = HolonType.Quest, ParentHolonId = parent.Id, CreatedByAvatarId = owner });
            var grandchild = await Save(new Holon { Id = Guid.NewGuid(), Name = "grandchild", ParentHolonId = child.Id, CreatedByAvatarId = owner });
            var parentId = parent.Id;

            async Task Check(string name, CosmicQuery<Holon> query, params Guid[] expected)
            {
                var plan = CosmicQueryPlanner.Plan(query, ProviderType.MongoDBOASIS,
                    new[] { new CosmicQueryTarget(ProviderType.MongoDBOASIS, MongoDBOASIS.CqlCapabilities) });
                Assert.IsFalse(plan.IsError, plan.Message);
                await database.RunCommandAsync<BsonDocument>("{profile:0}");
                await database.DropCollectionAsync("system.profile");
                await database.RunCommandAsync<BsonDocument>("{profile:2}");
                var read = await provider.ExecuteCosmicQueryAsync(plan.Result);
                await database.RunCommandAsync<BsonDocument>("{profile:0}");
                Assert.IsFalse(read.IsError, name + ": " + read.Message + read.Exception);
                CollectionAssert.AreEquivalent(expected, read.Result.Select(row => row.Id).ToArray(), name);
                var entries = (await database.GetCollection<BsonDocument>("system.profile")
                        .Find(FilterDefinition<BsonDocument>.Empty).ToListAsync())
                    .Where(entry => entry["ns"].AsString == DatabaseName + ".Holon" && entry.Contains("docsExamined")).ToList();
                Assert.AreNotEqual(0, entries.Count, name + ": nothing was profiled.");
                var examined = entries.Sum(entry => entry["docsExamined"].ToInt64());
                Console.WriteLine($"CQL_PLAN|MongoDBOASIS|{name}|docsExamined={examined}|collection={Noise + 3}|" +
                    string.Join(",", entries.Select(entry => entry.GetValue("planSummary", "").AsString)));
                Assert.IsFalse(entries.Any(entry => entry.GetValue("planSummary", "").AsString.StartsWith("COLLSCAN", StringComparison.Ordinal)), name);
                Assert.IsTrue(examined <= 20, $"{name} examined {examined} documents.");
            }

            static CosmicQuery<Holon> Query(Func<CosmicQuery<Holon>, Common.OASISResult<CosmicQuery<Holon>>> shape)
            {
                var built = shape(CosmicQuery<Holon>.Create());
                Assert.IsFalse(built.IsError, built.Message);
                return built.Result;
            }

            await Check("id", Query(q => q.Where(h => h.Id == parentId)), parent.Id);
            await Check("parent", Query(q => q.Where(h => h.ParentHolonId == parentId)), child.Id);
            await Check("owner", Query(q => q.Where(h => h.CreatedByAvatarId == owner)), parent.Id, child.Id, grandchild.Id);
            await Check("type", Query(q => q.Where(h => h.HolonType == HolonType.Quest)), child.Id);
            await Check("any child", Query(q => q.Where(h => h.Id == parentId).Result.WhereAnyChild(c => c.HolonType == HolonType.Quest)), parent.Id);
            await Check("any descendant", Query(q => q.Where(h => h.Id == parentId).Result
                .WhereAnyDescendant(c => c.Name == "grandchild", CosmicQueryTraversalOptions.Create(3, 10).Result)), parent.Id);

            // The one-time upgrade selects through its index, so a later activation reads no records.
            await database.RunCommandAsync<BsonDocument>("{profile:0}");
            await database.DropCollectionAsync("system.profile");
            await database.RunCommandAsync<BsonDocument>("{profile:2}");
            var again = new MongoDBOASIS(connection!, DatabaseName);
            Assert.IsFalse((await again.ActivateProviderAsync()).IsError);
            await database.RunCommandAsync<BsonDocument>("{profile:0}");
            var upgrade = (await database.GetCollection<BsonDocument>("system.profile").Find(FilterDefinition<BsonDocument>.Empty).ToListAsync())
                .Where(entry => entry["ns"].AsString == DatabaseName + ".Holon" && entry["op"].AsString == "query").ToList();
            Assert.AreNotEqual(0, upgrade.Count);
            Assert.AreEqual(0L, upgrade.Sum(entry => entry["docsExamined"].ToInt64()));
            await again.DeActivateProviderAsync();
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            await client.DropDatabaseAsync(DatabaseName);
        }
    }
}

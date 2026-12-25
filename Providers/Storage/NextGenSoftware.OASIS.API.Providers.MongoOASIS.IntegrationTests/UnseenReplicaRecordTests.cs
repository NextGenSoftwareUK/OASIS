using System;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.IntegrationTests;

public sealed class UnseenReplicaRecordTests
{
    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public async Task MongoReplicaTakesALaterVersionOfARecordItHasNeverSeen()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_UNSEEN_REPLICA_MONGO")
            ?? throw new InvalidOperationException("OASIS_UNSEEN_REPLICA_MONGO must name a disposable MongoDB replica set.");
        var database = "unseen_replica_" + Guid.NewGuid().ToString("N");
        try { await UnseenReplicaRecordScenario.RunAsync(new MongoDBOASIS.MongoDBOASIS(uri, database), ProviderType.MongoDBOASIS); }
        finally { await new MongoClient(uri).DropDatabaseAsync(database); }
    }

    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public Task MongoAcknowledgesARepeatedHeldDeliveryAndWritesNothing()
        => OnDisposableDatabaseAsync((target, stored) =>
            UnseenReplicaRecordScenario.RepeatedHeldDeliveryAsync(target, ProviderType.MongoDBOASIS, stored));

    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public Task MongoRefusesAnotherVersionIdAtTheHeldVersion()
        => OnDisposableDatabaseAsync(UnseenReplicaRecordScenario.HeldVersionUnderAnotherVersionIdIsRefusedAsync);

    [Fact]
    [Trait("Category", "UnseenReplicaRecord")]
    public Task MongoRefusesAChangedNameUnderTheHeldVersionId()
        => OnDisposableDatabaseAsync(UnseenReplicaRecordScenario.HeldVersionIdWithChangedNameIsRefusedAsync);

    private static async Task OnDisposableDatabaseAsync(Func<MongoDBOASIS.MongoDBOASIS, Func<Task<string>>, Task> test)
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_UNSEEN_REPLICA_MONGO")
            ?? throw new InvalidOperationException("OASIS_UNSEEN_REPLICA_MONGO must name a disposable MongoDB replica set.");
        var database = "held_replica_" + Guid.NewGuid().ToString("N");
        var client = new MongoClient(uri);
        async Task<string> Stored()
        {
            var text = new System.Text.StringBuilder();
            foreach (var name in new[] { "Holon", "CosmicReplicaHead", "CosmicWriteReceipt", "CosmicHolonLineageFence" })
                foreach (var row in await client.GetDatabase(database).GetCollection<MongoDB.Bson.BsonDocument>(name)
                    .Find(new MongoDB.Bson.BsonDocument()).Sort(new MongoDB.Bson.BsonDocument("_id", 1)).ToListAsync())
                    text.Append(name).Append(':').AppendLine(Convert.ToBase64String(MongoDB.Bson.BsonExtensionMethods.ToBson(row)));
            Assert.NotEqual(0, text.Length);
            return text.ToString();
        }
        try { await test(new MongoDBOASIS.MongoDBOASIS(uri, database), Stored); }
        finally { await client.DropDatabaseAsync(database); }
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using Xunit;
using Provider = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.IntegrationTests;

public sealed partial class CosmicConditionalWriteTests
{
    [Fact]
    public async Task PlainSaveWritesMarksOnlyWhileAReplicaFileCountsAsComplete()
    {
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        Assert.Equal(uri, Environment.GetEnvironmentVariable("OASIS_MONGO_REPLICA_SET_CONNECTION"));
        var name = "unqueued_mark_" + Guid.NewGuid().ToString("N");
        var marks = new List<string>();
        var settings = MongoClientSettings.FromConnectionString(uri);
        settings.ClusterConfigurator = cluster => cluster.Subscribe<MongoDB.Driver.Core.Events.CommandStartedEvent>(command =>
        {
            if (command.CommandName is not ("insert" or "update")) return;
            var target = command.Command[command.CommandName].AsString;
            if (target is "CosmicDestinationBinding" or "CosmicHolonOutboxSequence") lock (marks) marks.Add(target);
        });
        var provider = new Provider(uri, name);
        var client = new MongoClient(uri);
        try
        {
            Assert.False((await provider.ActivateProviderAsync()).IsError);
            var monitored = new MongoClient(settings);
            provider.Database.MongoClient = monitored;
            provider.Database.MongoDB = monitored.GetDatabase(name);

            var first = await provider.SaveHolonAsync(new Holon { Name = "no complete file" });
            Assert.False(first.IsError, first.Message);
            Assert.Empty(marks);

            var approvals = client.GetDatabase(name).GetCollection<BsonDocument>("CosmicDestinationBinding");
            var file = new BsonDocument("_id", "source:SQLLiteDBOASIS:file");
            await approvals.InsertOneAsync(new BsonDocument(file) { { "Filled", true } });

            var second = await provider.SaveHolonAsync(new Holon { Name = "one complete file" });
            Assert.False(second.IsError, second.Message);
            Assert.False((await approvals.Find(file).SingleAsync())["Filled"].AsBoolean);
            // Marked once for the save: one change to the shared document and one to the files.
            Assert.Equal(2, marks.Count);
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            await client.DropDatabaseAsync(name);
        }
    }

    [Fact]
    public async Task PlainSaveDeletePurgeAndHostedSyncWriteClearAFileBeingFilled()
    {
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        Assert.Equal(uri, Environment.GetEnvironmentVariable("OASIS_MONGO_REPLICA_SET_CONNECTION"));
        var name = "filling_mark_" + Guid.NewGuid().ToString("N");
        var provider = new Provider(uri, name);
        var client = new MongoClient(uri);
        try
        {
            Assert.False((await provider.ActivateProviderAsync()).IsError);
            var record = new Holon { Name = "already copied" };
            var purged = new Holon { Name = "already copied, then purged" };
            Assert.False((await provider.SaveHolonAsync(record)).IsError);
            Assert.False((await provider.SaveHolonAsync(purged)).IsError);
            var approvals = client.GetDatabase(name).GetCollection<BsonDocument>("CosmicDestinationBinding");
            var file = new BsonDocument("_id", "source:SQLLiteDBOASIS:file");
            await approvals.InsertOneAsync(new BsonDocument(file) { { "Filled", false } });

            // Each write is made while the file is being filled, after its record would have been copied.
            async Task ClearsTheRun(Func<Task> write)
            {
                await approvals.UpdateOneAsync(file, new BsonDocument("$set", new BsonDocument("RefillId", Guid.NewGuid().ToString("D"))));
                await write();
                var row = await approvals.Find(file).SingleAsync();
                Assert.False(row.Contains("RefillId"));
                Assert.False(row["Filled"].AsBoolean);
            }

            await ClearsTheRun(async () =>
            {
                record.Name = "changed by a plain save";
                Assert.False((await provider.SaveHolonAsync(record)).IsError);
            });
            await ClearsTheRun(async () => Assert.False((await provider.DeleteHolonAsync(record.Id)).IsError));
            await ClearsTheRun(() => provider.PurgeHolonAsync(purged.Id, default));
            await ClearsTheRun(async () =>
            {
                var id = Guid.NewGuid();
                var applied = await provider.ApplyDomainMutationAsync(new NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization.HostedSyncFanOutItem
                {
                    OperationId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = id,
                    EntityType = NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization.HyperDriveEntityTypes.Quest,
                    Kind = NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization.SyncOperationKind.Upsert,
                    VersionId = Guid.NewGuid(),
                    PayloadJson = $"{{\"holonId\":\"{id:D}\",\"holonType\":{(int)NextGenSoftware.OASIS.API.Core.Enums.HolonType.Quest},\"name\":\"synced\"}}"
                }, default);
                Assert.False(applied.IsError, applied.Message);
            });
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            await client.DropDatabaseAsync(name);
        }
    }
}

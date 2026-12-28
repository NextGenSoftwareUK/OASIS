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
}

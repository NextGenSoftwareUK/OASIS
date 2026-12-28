using System;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

internal static class ReplicaFileStatus
{
    /// <summary>Whether the file is registered as filled, and the records it may not have yet: those still waiting in the
    /// main store's queue and those a fill could not verify.</summary>
    public static async Task<HolonReplicationUnfinished> ReadAsync(IMongoDatabase database,
        MongoDBOASIS main, SQLLiteDBOASIS file)
    {
        var source = (await main.CaptureStorageIdentityAsync()).Result;
        var target = (await file.CaptureStorageIdentityAsync()).Result;
        var outbox = main.GetBoundHolonReplicationOutbox(source).Result;
        // Read directly, as renewing the registration would mark the file as seen.
        var registration = await database.GetCollection<BsonDocument>("CosmicDestinationBinding")
            .Find(new BsonDocument("_id", new BsonDocument("$regex", target.BindingFingerprint))).SingleOrDefaultAsync();
        var filled = registration != null && registration.GetValue("Filled", false).ToBoolean()
            && !registration.GetValue("Retired", false).ToBoolean();
        var waiting = await ((IHolonReplicationUnfinishedRecords)outbox).ReadUnfinishedRecordsAsync(target, 1000);
        Assert.False(waiting.IsError, waiting.Message);
        var unverified = await ((IHolonReplicaRefillSource)main).ReadUnservedRecordsAsync(source, target);
        return new HolonReplicationUnfinished(waiting.Result.Records.Concat(unverified),
            filled && waiting.Result.IsComplete);
    }
}

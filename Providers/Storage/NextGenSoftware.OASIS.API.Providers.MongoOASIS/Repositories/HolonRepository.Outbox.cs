using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    private static CreateIndexModel<BsonDocument>[] PrimaryOutboxIndexes()=>new[]{
        new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("Sequence"),new CreateIndexOptions{Unique=true,Name="cosmic_holon_outbox_sequence_v1"}),
        new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("OperationId").Ascending("TargetId"),new CreateIndexOptions{Unique=true,Name="cosmic_holon_outbox_operation_target_v1"}),
        new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("TargetId").Ascending("Sequence"),new CreateIndexOptions{Name="cosmic_holon_outbox_target_order_v1"}),
        new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("TargetId").Ascending("Records.Id"),new CreateIndexOptions{Name="cosmic_holon_outbox_target_records_v1"})};
    internal void EnsurePrimaryOutboxIndexes()
    {
        var database = _dbContext.MongoDB;
        database.GetCollection<BsonDocument>("CosmicHolonOutbox").Indexes.CreateMany(PrimaryOutboxIndexes());
        MongoHolonMigrationFence.EnsureSchema(database);
    }
    internal async Task EnsurePrimaryOutboxIndexesAsync()
    {
        var database = _dbContext.MongoDB;
        await database.GetCollection<BsonDocument>("CosmicHolonOutbox").Indexes.CreateManyAsync(PrimaryOutboxIndexes()).ConfigureAwait(false);
        await MongoHolonMigrationFence.EnsureSchemaAsync(database).ConfigureAwait(false);
    }

    private async Task WritePrimaryHolonObligationsAsync(IMongoDatabase database,IClientSessionHandle session,ConditionalHolonPlan plan,Guid actor,
        string payload,DateTime now,CancellationToken cancellationToken)
    {
        await MongoDestinationBindings.ApproveAsync(database, session, plan.ReplicationEnrollment,
            plan.OperationId, cancellationToken).ConfigureAwait(false);
        await InsertObligationsAsync(database, session, plan.OperationId, plan.ReplicationEnrollment, plan.Authority,
            actor, payload, now, cancellationToken).ConfigureAwait(false);
    }

    private async Task InsertObligationsAsync(IMongoDatabase database,IClientSessionHandle session,Guid operationId,
        HolonReplicationEnrollment enrollment,ProviderType authority,Guid actor,string payload,DateTime now,CancellationToken cancellationToken,
        System.Collections.Generic.IReadOnlyCollection<string> holders=null)
    {
        // The counter shares the graph transaction: rolled-back source writes cannot consume or expose an obligation sequence.
        var counters=database.GetCollection<BsonDocument>("CosmicHolonOutboxSequence");
        var targetCount=enrollment.TargetIds.Count;
        var counter=await counters.FindOneAndUpdateAsync(session,new BsonDocument("_id","primary-holon-outbox-v1"),
            new BsonDocument("$inc",new BsonDocument("Value",(long)targetCount)),new FindOneAndUpdateOptions<BsonDocument>{IsUpsert=true,ReturnDocument=ReturnDocument.After},cancellationToken).ConfigureAwait(false);
        if(counter==null || !counter.TryGetValue("Value",out var value) || !value.IsInt64 || value.AsInt64<targetCount)
            throw new InvalidDataException("The primary outbox sequence is invalid.");
        await MongoDestinationBindings.UnfillMissedAsync(database, session, enrollment, cancellationToken, holders).ConfigureAwait(false);
        var sequence=value.AsInt64-targetCount;
        var collection=database.GetCollection<BsonDocument>("CosmicHolonOutbox");
        var newest=await collection.Find(session,FilterDefinition<BsonDocument>.Empty).Sort(new BsonDocument("Sequence",-1)).Limit(1).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if(newest!=null && (!newest.TryGetValue("Sequence",out var highest) || !highest.IsInt64 || highest.AsInt64>sequence))
            throw new InvalidDataException("The primary outbox sequence regressed behind retained obligations.");
        var digest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        // Listed on each row so a refill can find the deliveries for a record without reading payloads.
        var delivery=CommittedHolonReplicaPayload.ReadForTarget(payload,enrollment.TargetIds[0]);
        var records=new BsonArray(HolonGraphWritePlan.Create(delivery.Roots,delivery.SaveChildren,delivery.Recursive,delivery.MaxChildDepth,0)
            .Nodes.Select(node=>new BsonDocument{{"Id",node.Snapshot.Id.ToString("D")},{"Version",node.Snapshot.Version},
                {"VersionId",node.Snapshot.VersionId.ToString("D")}}));
        foreach(var target in enrollment.TargetIds)
        {
            sequence=checked(sequence+1);
            await collection.InsertOneAsync(session,new BsonDocument{
                {"_id",operationId.ToString("D")+":"+target},{"Format",1},{"Sequence",sequence},
                {"OperationId",operationId.ToString("D")},{"TargetId",target},{"SourceId",enrollment.SourceId},
                {"SourceAuthority",authority.ToString()},{"ActorId",actor.ToString("D")},
                {"PayloadJson",payload},{"PayloadDigest",digest},{"CreatedAtUtcTicks",now.Ticks},
                {"DeliveryState","Pending"},{"AttemptCount",0},{"LeaseToken",""},{"LeaseWorkerId",""},
                {"LeaseUntilUtcTicks",0L},{"NextAttemptUtcTicks",0L},{"CompletedAtUtcTicks",0L},
                {"LastErrorCode",BsonNull.Value},{"LastErrorMessage",BsonNull.Value},
                {"RecoveryEvidenceJson",BsonNull.Value},{"RecoveryEvidenceDigest",BsonNull.Value},
                {"Records",records},{"IsDelete",delivery.Operation!=ConditionalHolonOperation.Save}
            },cancellationToken:cancellationToken).ConfigureAwait(false);
        }
    }
}

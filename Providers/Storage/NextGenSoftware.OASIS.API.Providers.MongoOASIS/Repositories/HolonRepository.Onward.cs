using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NativeHolon = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    /// <summary>Queues a change received from another store for this store's other approved destinations, in the
    /// receiving transaction and under the original operation id. The origin, and every destination the origin already
    /// queued for, are left out, so a change never travels back.</summary>
    private async Task WriteOnwardObligationsAsync(IMongoDatabase database, IClientSessionHandle session,
        CommittedHolonReplicaRequest received, CosmicStorageIdentity self, CommittedHolonReplicaPlan plan,
        IReadOnlyDictionary<Guid, BsonDocument> bodies, DateTime now, CancellationToken token)
    {
        // Without the origin's routes and this store's own identity it cannot be known who already has the change.
        if (received == null || self == null || received.NativeRoutes.Count == 0)
        {
            await MongoDestinationBindings.UnfillUnqueuedAsync(database, session, token).ConfigureAwait(false);
            return;
        }
        var origin = received.NativeRoutes[0];
        var holders = new HashSet<string>(received.NativeRoutes.Select(route => route.TargetStorage.BindingFingerprint),
            StringComparer.Ordinal) { origin.SourceStorage.BindingFingerprint };
        // Limit: a change carrying concrete types is not queued onward, so other files are left incomplete.
        if (received.SourceConcreteTypes != null)
        {
            await MongoDestinationBindings.UnfillUnqueuedAsync(database, session, token, self, holders).ConfigureAwait(false);
            return;
        }
        var onward = (await MongoDestinationBindings.ReadApprovedAsync(database, session, self, token).ConfigureAwait(false))
            .Where(route => !holders.Contains(route.TargetStorage.BindingFingerprint))
            .Select(route => new HolonReplicationRouteBinding(self, route.TargetStorage, origin.PolicyBinding))
            .ToList();
        if (onward.Count == 0)
        {
            // Still updates the document a file registration updates, so an overlapping registration is seen on retry.
            await database.GetCollection<BsonDocument>("CosmicHolonOutboxSequence").UpdateOneAsync(session,
                new BsonDocument("_id", "primary-holon-outbox-v1"), new BsonDocument("$inc", new BsonDocument("Unqueued", 1L)),
                new UpdateOptions { IsUpsert = true }, token).ConfigureAwait(false);
        }
        else
        {
            var records = bodies.ToDictionary(pair => pair.Key, pair => DataHelper.ConvertMongoEntityToOASISHolon(
                BsonSerializer.Deserialize<NativeHolon>(pair.Value), false));
            foreach (var record in records)
                record.Value.Children = plan.ChildIds[record.Key].Select(id => records[id]).ToList();
            var enrollment = new HolonReplicationEnrollment(onward[0].SourceId, onward.Select(route => route.TargetId), self, onward);
            var payload = CommittedHolonReplicaPayload.Capture(new CommittedHolonReplicaRequest(received.OperationId,
                enrollment.SourceId, ProviderType.MongoDBOASIS, received.ActorId, received.Operation,
                plan.RootIds.Select(id => records[id]).ToList(), received.SaveChildren, received.Recursive,
                received.MaxChildDepth, enrollment.NativeRoutes));
            await InsertObligationsAsync(database, session, received.OperationId, enrollment, ProviderType.MongoDBOASIS,
                received.ActorId, payload, records.Values.ToList(), received.Operation != ConditionalHolonOperation.Save,
                now, token, holders).ConfigureAwait(false);
        }
        await database.GetCollection<BsonDocument>("CosmicReplicaHead").UpdateManyAsync(session,
            new BsonDocument("_id", new BsonDocument("$in", new BsonArray(bodies.Keys.Select(id => id.ToString("D"))))),
            new BsonDocument("$set", new BsonDocument("Forwarded", true)), cancellationToken: token).ConfigureAwait(false);
    }
}

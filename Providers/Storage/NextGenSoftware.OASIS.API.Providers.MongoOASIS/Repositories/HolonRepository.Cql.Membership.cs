using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    /// <summary>Records written before the current projection schema, or by a newer one. Both bounds of the $ne are
    /// answered by the schema index, so a current collection examines no documents.</summary>
    private static BsonDocument StaleCqlMembership()
        => new(MongoCqlMembership.SchemaField, new BsonDocument("$ne", MongoCqlMembership.SchemaVersion));

    // One-time upgrade: a record is rewritten once and then never selected again. Batches are independent, so an
    // interrupted upgrade resumes at the next activation. There is no overall deadline that a large store could exceed.
    internal async Task UpgradeCqlMembershipAsync()
    {
        var records = _dbContext.MongoDB.GetCollection<BsonDocument>("Holon");
        var filter = StaleCqlMembership();
        using var cursor = await records.FindAsync(filter, new FindOptions<BsonDocument>
        { BatchSize = 64 }).ConfigureAwait(false);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
            foreach (var observed in cursor.Current)
            {
                var schema = observed.GetValue(MongoCqlMembership.Field, BsonNull.Value);
                if (!schema.IsBsonNull)
                {
                    if (!schema.IsBsonDocument || !schema.AsBsonDocument.TryGetValue("schema", out var value) ||
                        !value.IsInt32 || value.AsInt32 != 0)
                        throw new InvalidDataException("Unsupported Mongo CQL membership projection schema.");
                }
                var canonical = BsonSerializer.Deserialize<Entities.Holon>(observed);
                var projection = MongoCqlMembership.Build(canonical.HolonId, canonical.ChildRoleManifestJson);
                // A concurrent save must not receive membership from an older observation.
                var condition = new BsonDocument { { "_id", observed["_id"] },
                    { "$expr", new BsonDocument("$eq", new BsonArray { "$$ROOT", new BsonDocument("$literal", observed) }) } };
                var updated = await records.UpdateOneAsync(condition,
                    new BsonDocument("$set", new BsonDocument(MongoCqlMembership.Field, projection)),
                    cancellationToken: default).ConfigureAwait(false);
                if (updated.MatchedCount != 1)
                    throw new InvalidDataException("Mongo record changed during CQL membership upgrade; activation was not published.");
            }
    }

    private async Task ValidateCqlMembershipAsync(IClientSessionHandle session,
        Func<AggregateOptions> options, CancellationToken cancellation)
    {
        var pipeline = new[] { new BsonDocument("$match", StaleCqlMembership()),
            new BsonDocument("$limit", 1), new BsonDocument("$project", new BsonDocument("_id", 1)) };
        using var cursor = await _dbContext.Holon.AggregateAsync<BsonDocument>(session, pipeline,
            options(), cancellation).ConfigureAwait(false);
        if (await cursor.MoveNextAsync(cancellation).ConfigureAwait(false) && System.Linq.Enumerable.Any(cursor.Current))
            throw new InvalidDataException("Mongo CQL membership projection is missing or of another schema; activate a compatible provider to upgrade older records.");
    }
}

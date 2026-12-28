using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    /// <summary>Name of the plain lookup index on the logical holon identity.</summary>
    internal const string LogicalIdentityLookupIndexName = "cosmic_holon_logical_id_v1";
    /// <summary>Name of the claim index that lets a claim be released or replaced by its holon without reading every claim.</summary>
    internal const string UniqueKeyHolderIndexName = "cosmic_unique_key_holder_v1";

    // The unique identity index is partial (only records that carry a provider storage key), and MongoDB can answer a query from a
    // partial index only when the query itself implies the partial filter. Every point read, ownership read, revision check and
    // native observation filters on HolonId alone, so without a plain index each of them scans the whole Holon collection and a
    // write gets slower with every record stored. The claim collection is keyed by _id (the claim) but is released and replaced by
    // (HolonId, Scope) on every write, which scanned the whole claim collection the same way.
    private static CreateIndexModel<BsonDocument> LogicalIdentityLookupIndex()
        => new(Builders<BsonDocument>.IndexKeys.Ascending("HolonId"), new CreateIndexOptions { Name = LogicalIdentityLookupIndexName });

    private static CreateIndexModel<BsonDocument> UniqueKeyHolderIndex()
        => new(Builders<BsonDocument>.IndexKeys.Ascending("HolonId").Ascending("Scope"), new CreateIndexOptions { Name = UniqueKeyHolderIndexName });

    // Children of a parent, the holons an avatar owns and all holons of one type. Not unique.
    private static CreateIndexModel<BsonDocument>[] RelationLookupIndexes()
        => new[]
        {
            Lookup("oasis_holon_parent_v1", "ParentHolonId", "DeletedDate", "HolonType"),
            Lookup("oasis_holon_owner_v1", "CreatedByAvatarId", "DeletedDate", "HolonType"),
            Lookup("oasis_holon_type_v1", "HolonType", "DeletedDate"),
            // Finds records awaiting the CQL membership upgrade without reading the current ones.
            Lookup("oasis_holon_cql_schema_v1", MongoCqlMembership.SchemaField)
        };

    private static CreateIndexModel<BsonDocument> Lookup(string name, params string[] fields)
    {
        var keys = new BsonDocument();
        foreach (var field in fields) keys.Add(field, 1);
        return new CreateIndexModel<BsonDocument>(keys, new CreateIndexOptions { Name = name });
    }

    internal void EnsureLookupIndexes()
    {
        var database = _dbContext.MongoDB;
        database.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName).Indexes.CreateOne(LogicalIdentityLookupIndex());
        database.GetCollection<BsonDocument>("CosmicUniqueKey").Indexes.CreateOne(UniqueKeyHolderIndex());
        database.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName).Indexes.CreateMany(RelationLookupIndexes());
    }

    internal async Task EnsureLookupIndexesAsync()
    {
        var database = _dbContext.MongoDB;
        await database.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName).Indexes.CreateOneAsync(LogicalIdentityLookupIndex()).ConfigureAwait(false);
        await database.GetCollection<BsonDocument>("CosmicUniqueKey").Indexes.CreateOneAsync(UniqueKeyHolderIndex()).ConfigureAwait(false);
        await database.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName).Indexes.CreateManyAsync(RelationLookupIndexes()).ConfigureAwait(false);
    }
}

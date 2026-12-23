using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal const string OChainWindowIndexName = "oasis_ochain_window_v1";
    private const string OChainWindowPath = "MetaData." + OChainStamp.WindowKey;

    /// <summary>
    /// The index behind the hourly OCHAIN lookup. It is partial, so holons without a stamp add nothing to it, and it is only
    /// created on a node that has OCHAIN switched on.
    /// </summary>
    internal Task EnsureOChainWindowIndexAsync()
        => _dbContext.MongoDB.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending(OChainWindowPath), new CreateIndexOptions<BsonDocument>
            {
                Name = OChainWindowIndexName,
                PartialFilterExpression = Builders<BsonDocument>.Filter.Exists(OChainWindowPath)
            }));
}

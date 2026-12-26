using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using DataHelper = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers.DataHelper;
using Holon = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal const string OChainWindowIndexName = "oasis_ochain_window_v1";
    internal const string OChainParentIndexName = "oasis_ochain_parent_v1";
    private const string OChainWindowPath = "MetaData." + OChainStamp.WindowKey;

    /// <summary>
    /// The indexes behind the hourly OCHAIN lookup and the walk down a tree. The first is partial, so holons without a stamp add
    /// nothing to it. Both are only created on a node that has OCHAIN switched on.
    /// </summary>
    internal Task EnsureOChainIndexesAsync()
        => _dbContext.MongoDB.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName).Indexes.CreateManyAsync(new[]
        {
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending(OChainWindowPath), new CreateIndexOptions<BsonDocument>
            {
                Name = OChainWindowIndexName,
                PartialFilterExpression = Builders<BsonDocument>.Filter.Exists(OChainWindowPath)
            }),
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending(nameof(Holon.ParentHolonId)),
                new CreateIndexOptions { Name = OChainParentIndexName })
        });

    internal Task<IReadOnlyList<IHolon>> LoadOChainChildrenAsync(IReadOnlyCollection<Guid> parents, int maximum, CancellationToken cancellationToken)
        => WithinCapturedHolonReadAsync<IReadOnlyList<IHolon>>(async owner =>
        {
            try
            {
                // Deleted holons too: a holon that was only marked deleted in the database must not disappear from the check.
                var rows = await owner.ReadDocumentsAsync(Builders<Holon>.Filter.In(row => row.ParentHolonId, parents),
                    Math.Clamp(maximum, 1, 10000)).ConfigureAwait(false);
                return rows.Select(row => DataHelper.ConvertMongoEntityToOASISHolon(BsonSerializer.Deserialize<Holon>(row), false)).ToList();
            }
            catch (MongoCqlLimitException) { throw new OChainException(OChainException.TooLargeCode, "There are too many holons to read at once."); }
        }, cancellationToken, allowStandaloneLegacy: true);

    internal Task<IReadOnlyList<IHolon>> ReadOChainVersionsAsync(IHolon current, int minimumVersion, int maximumPayloadBytes, CancellationToken cancellationToken)
        => WithinCapturedHolonReadAsync<IReadOnlyList<IHolon>>(async owner =>
        {
            var documents = await owner.ReadDocumentsAsync(Builders<Holon>.Filter.Eq(row => row.HolonId, current.Id), 1).ConfigureAwait(false);
            if (documents.Count == 0) return Array.Empty<IHolon>();
            if (documents[0].ToBson().Length > maximumPayloadBytes)
                throw new OChainException(OChainException.HistoryCode, "The saved versions are larger than " + maximumPayloadBytes + " bytes.");
            return MongoNativeHolonHistory.Read(documents[0], requireUniqueLogicalVersions: false)
                .Where(row => row.Version >= minimumVersion && row.Version < current.Version).ToList();
        }, cancellationToken, allowStandaloneLegacy: true);

    /// <summary>Only the stamps, through the partial index, with deleted holons included: a deletion is a change to anchor too.</summary>
    internal async Task<IReadOnlyList<string>> ListOChainStampsAsync(string window, CancellationToken cancellationToken)
    {
        var rows = await _dbContext.MongoDB.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName)
            .Find(Builders<BsonDocument>.Filter.Eq(OChainWindowPath, window))
            .Project(Builders<BsonDocument>.Projection.Exclude("_id").Include("MetaData." + OChainStamp.MetadataKey))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => row.GetValue("MetaData", null) as BsonDocument)
            .Select(metaData => metaData?.GetValue(OChainStamp.MetadataKey, null) as BsonString)
            .Where(stamp => stamp != null).Select(stamp => stamp.Value).ToList();
    }
}

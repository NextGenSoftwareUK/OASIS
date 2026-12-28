using System.Linq;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using Holon = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal const string ParentIndexName = "oasis_holon_parent_v1";

    /// <summary>The index behind reading the children of holons, which happens once for each level of a tree.</summary>
    internal async Task EnsureParentIndexAsync()
    {
        try
        {
            await _dbContext.Holon.Indexes.CreateOneAsync(new CreateIndexModel<Holon>(
                Builders<Holon>.IndexKeys.Ascending(row => row.ParentHolonId), new CreateIndexOptions { Name = ParentIndexName })).ConfigureAwait(false);
        }
        catch (MongoCommandException conflict) when (conflict.Code == 85 || conflict.Code == 86)
        {
            // MongoDB rejects an equivalent index under a different name. That one already serves these reads, so it is kept.
            using var indexes = await _dbContext.Holon.Indexes.ListAsync().ConfigureAwait(false);
            if (!(await indexes.ToListAsync().ConfigureAwait(false)).Any(IsParentIndex)) throw;
        }
    }

    private static bool IsParentIndex(BsonDocument index)
        => index.TryGetValue("key", out var key) && key.IsBsonDocument && key.AsBsonDocument.ElementCount == 1
            && key.AsBsonDocument.TryGetValue(nameof(Holon.ParentHolonId), out var direction) && direction.IsNumeric
            && !index.Contains("partialFilterExpression") && !index.GetValue("sparse", false).ToBoolean() && !index.Contains("collation");
}

using System.Collections.Generic;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class AvatarRepository
{
    // Sign-in, token refresh, verification and reset lookups. Deliberately not unique: unique username and email
    // indexes need a duplicate check on live data first.
    private static IEnumerable<CreateIndexModel<Avatar>> AvatarLookupIndexes()
    {
        foreach (var field in new[] { "Username", "Email", "VerificationToken", "ResetToken", "RefreshToken", "RefreshTokens.Token" })
            yield return new CreateIndexModel<Avatar>(new BsonDocument(field, 1),
                new CreateIndexOptions { Name = "oasis_avatar_lookup_" + field.Replace('.', '_').ToLowerInvariant() });
    }

    private static IEnumerable<CreateIndexModel<AvatarDetail>> AvatarDetailLookupIndexes()
    {
        foreach (var field in new[] { "Username", "Email" })
            yield return new CreateIndexModel<AvatarDetail>(new BsonDocument(field, 1),
                new CreateIndexOptions { Name = "oasis_avatar_detail_lookup_" + field.ToLowerInvariant() });
    }

    internal void EnsureLookupIndexes()
    {
        _dbContext.Avatar.Indexes.CreateMany(AvatarLookupIndexes());
        _dbContext.AvatarDetail.Indexes.CreateMany(AvatarDetailLookupIndexes());
    }

    internal async Task EnsureLookupIndexesAsync()
    {
        await _dbContext.Avatar.Indexes.CreateManyAsync(AvatarLookupIndexes()).ConfigureAwait(false);
        await _dbContext.AvatarDetail.Indexes.CreateManyAsync(AvatarDetailLookupIndexes()).ConfigureAwait(false);
    }
}

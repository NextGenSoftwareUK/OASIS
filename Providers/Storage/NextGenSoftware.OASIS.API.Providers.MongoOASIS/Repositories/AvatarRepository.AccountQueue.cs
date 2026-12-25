using System;
using System.Collections.Generic;
using System.Linq;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class AvatarRepository
{
    internal Func<IReadOnlyList<ProviderType>> AccountTargets { get; set; } = () => Array.Empty<ProviderType>();

    private BsonDocument[] RemovalRows(Guid id, bool detailOnly)
    {
        var kinds = detailOnly ? new[] { AccountRecordKind.AvatarDetail }
            : new[] { AccountRecordKind.Avatar, AccountRecordKind.AvatarDetail };
        return AccountTargets().SelectMany(target => kinds.Select(kind => MongoAccountQueue.Removal(kind, id, target))).ToArray();
    }

    private IMongoCollection<BsonDocument> RemovalQueue =>
        _dbContext.MongoDB.GetCollection<BsonDocument>(MongoAccountQueue.RemovalCollection);
}

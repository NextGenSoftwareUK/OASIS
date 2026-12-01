using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal async Task<CosmicConcreteTypeRegistration> RegisterConcreteManifestWithinTransactionAsync(
        IClientSessionHandle session, CosmicConcreteTypeManifest manifest, Func<AggregateOptions> options, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (session == null || !session.IsInTransaction)
            throw new InvalidOperationException("Concrete manifest registration requires a held MongoDB write transaction.");
        var database = NativeTransactionDatabase;
        var identity = await ReadHeldStorageIdentityAsync(session, token).ConfigureAwait(false);
        var namespaces = await MongoConcreteTypeStorage.CaptureNamespacesAsync(database, token).ConfigureAwait(false);
        var root = database.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName);
        using var cursor = await root.Indexes.ListAsync(token).ConfigureAwait(false);
        var indexes = new List<BsonDocument>();
        while (await cursor.MoveNextAsync(token).ConfigureAwait(false))
            foreach (var index in cursor.Current)
            {
                token.ThrowIfCancellationRequested();
                if (indexes.Count >= 64)
                    throw new InvalidOperationException("MongoDB root index inventory exceeds its verification bound.");
                indexes.Add(index.DeepClone().AsBsonDocument);
            }
        var storage = new MongoConcreteTypeStorage(database, session, identity, namespaces, options, token);
        return await storage.RegisterWithinOwnerAsync(manifest, indexes).ConfigureAwait(false);
    }
}

// FROZEN BASELINE: verbatim copy of Core Services/Subscriptions/VerifiedMongoIndexes.cs at Core commit ba4d9c3 (deleted from Core by the holon port).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline
{
    public static class VerifiedMongoIndexes
    {
        public static async Task EnsureAsync<T>(IMongoCollection<T> collection, IReadOnlyList<CreateIndexModel<T>> models, CancellationToken cancellationToken)
        {
            List<BsonDocument> catalog;
            try
            {
                using var cursor = await collection.Indexes.ListAsync(cancellationToken).ConfigureAwait(false);
                catalog = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (MongoCommandException error) when (error.Code == 26)
            {
                // NamespaceNotFound means this collection has no indexes to verify.
                catalog = new List<BsonDocument>();
            }

            var render = new RenderArgs<T>(collection.DocumentSerializer, BsonSerializer.SerializerRegistry);
            var missing = new List<CreateIndexModel<T>>();
            foreach (var model in models)
            {
                var options = model.Options;
                if (string.IsNullOrEmpty(options?.Name))
                    throw new ArgumentException("An explicit MongoDB index name is required.");
                var current = catalog.SingleOrDefault(index => index["name"] == options.Name);
                if (current == null)
                {
                    missing.Add(model);
                    continue;
                }

                var partial = (options as CreateIndexOptions<T>)?.PartialFilterExpression?.Render(render);
                if (!current["key"].AsBsonDocument.Equals(model.Keys.Render(render))
                    || current.GetValue("unique", false).ToBoolean() != (options.Unique ?? false)
                    || !current.GetValue("partialFilterExpression", BsonNull.Value).Equals((BsonValue)partial ?? BsonNull.Value)
                    || current.GetValue("sparse", false).ToBoolean()
                    || current.GetValue("hidden", false).ToBoolean()
                    || current.Contains("expireAfterSeconds") || current.Contains("collation"))
                    throw new InvalidOperationException($"MongoDB index {options.Name} differs from its required definition.");
            }

            if (missing.Count != 0)
                await collection.Indexes.CreateManyAsync(missing, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }
}

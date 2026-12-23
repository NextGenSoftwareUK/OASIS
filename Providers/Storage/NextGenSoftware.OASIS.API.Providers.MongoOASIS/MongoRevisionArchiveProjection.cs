using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

// Records saved before version records existed still carry their whole history in an embedded array.
// Only a read that asks for a version may transfer it: every other read leaves it on the server, so it
// costs no bandwidth and never counts towards a result byte limit.
internal static class MongoRevisionArchiveProjection
{
    private static BsonDocument Exclusion => new(MongoNativeHolonHistory.Field, 0);

    internal static BsonDocument[] Without(IEnumerable<BsonDocument> pipeline)
    {
        var stages = pipeline.Select(Nested).ToList();
        // Keep the stages that must come first (and leading matches, so index selection is unchanged) ahead.
        var position = 0;
        while (position < stages.Count && Leading.Contains(stages[position].GetElement(0).Name)) position++;
        if (position == 0 || stages[position - 1].GetElement(0).Name != "$documents")
            stages.Insert(position, new BsonDocument("$project", Exclusion));
        return stages.ToArray();
    }

    private static readonly HashSet<string> Leading = new() { "$match", "$geoNear", "$documents", "$collStats", "$indexStats" };

    // Joined and unioned records must not carry their archive into the result either.
    private static BsonDocument Nested(BsonDocument stage)
    {
        var operation = stage.GetElement(0);
        if (operation.Name != "$lookup" && operation.Name != "$unionWith") return stage;
        var body = operation.Value.IsString ? new BsonDocument("coll", operation.Value) : operation.Value.AsBsonDocument.DeepClone().AsBsonDocument;
        if (operation.Name == "$lookup" && !body.Contains("from")) return stage;
        var inner = body.TryGetValue("pipeline", out var existing)
            ? existing.AsBsonArray.Select(item => item.AsBsonDocument) : Enumerable.Empty<BsonDocument>();
        body["pipeline"] = new BsonArray(Without(inner));
        return new BsonDocument(operation.Name, body);
    }

    private static IFindFluent<T, T> Live<T>(IFindFluent<T, T> find)
        => find.Project<T>(Builders<T>.Projection.Exclude(MongoNativeHolonHistory.Field));

    internal static IFindFluent<T, T> FindLive<T>(this IMongoCollection<T> records, FilterDefinition<T> filter,
        FindOptions options = null) => Live(records.Find(filter, options));
    internal static IFindFluent<T, T> FindLive<T>(this IMongoCollection<T> records, Expression<Func<T, bool>> filter,
        FindOptions options = null) => Live(records.Find(filter, options));
    internal static IFindFluent<T, T> FindLive<T>(this IMongoCollection<T> records, IClientSessionHandle session,
        FilterDefinition<T> filter, FindOptions options = null) => Live(records.Find(session, filter, options));
    internal static IFindFluent<T, T> FindLive<T>(this IMongoCollection<T> records, IClientSessionHandle session,
        Expression<Func<T, bool>> filter, FindOptions options = null) => Live(records.Find(session, filter, options));

    internal static Task<IAsyncCursor<T>> FindLiveAsync<T>(this IMongoCollection<T> records, FilterDefinition<T> filter,
        CancellationToken cancellationToken = default) => records.FindLive(filter).ToCursorAsync(cancellationToken);
    internal static Task<IAsyncCursor<T>> FindLiveAsync<T>(this IMongoCollection<T> records, Expression<Func<T, bool>> filter,
        CancellationToken cancellationToken = default) => records.FindLive(filter).ToCursorAsync(cancellationToken);
}

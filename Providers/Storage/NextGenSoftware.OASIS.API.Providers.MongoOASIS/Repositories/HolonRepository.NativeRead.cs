using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    // Stages and operators that reach other collections or documents, write, run code or read server state.
    private static readonly HashSet<string> RefusedNativeOperators = new(StringComparer.Ordinal)
    {
        "$lookup","$graphLookup","$unionWith","$out","$merge","$function","$accumulator","$where","$documents",
        "$collStats","$indexStats","$currentOp","$listSessions","$listLocalSessions","$planCacheStats","$changeStream",
        "$listSearchIndexes","$search","$searchMeta","$vectorSearch","$queryStats","$listSampledQueries","$shardedDataDistribution"
    };

    /// <summary>Q58 MongoDB: the caller's pipeline runs after the mandatory visibility source stages, may not reach any
    /// other document or collection, write or run code, and is projected to identities only.</summary>
    internal async Task<IReadOnlyList<Guid>> ExecuteNativeReadAsync(IReadOnlyList<BsonDocument> visibleSource, CosmicNativeRead read,
        int maximumResults, CancellationToken cancellationToken)
    {
        BsonArray stages;
        try { stages = BsonSerializer.Deserialize<BsonArray>(read.Text); }
        catch (Exception cause) { throw new MongoNativeReadRefusedException("A MongoDB native read is a JSON array of aggregation stages.", cause); }
        if (stages.Count > 32) throw new MongoNativeReadRefusedException("A MongoDB native read has at most 32 stages.");
        BsonValue Bound(BsonValue node) => node switch
        {
            BsonString text when text.Value.Length > 2 && text.Value[0] == '{' && text.Value[^1] == '}' && read.Parameters.TryGetValue(text.Value.Substring(1, text.Value.Length - 2), out var value)
                => value is string parameterText && parameterText.StartsWith("$", StringComparison.Ordinal)
                    ? throw new MongoNativeReadRefusedException("MongoDB native read string parameters may not start with '$' (they would read as field paths).")
                    : BsonValue.Create(value is Guid id ? id.ToString("D") : value),
            BsonDocument document => new BsonDocument(document.Elements.Select(element =>
            {
                if (RefusedNativeOperators.Contains(element.Name))
                    throw new MongoNativeReadRefusedException("The native read uses the refused MongoDB operator " + element.Name + ".");
                return new BsonElement(element.Name, Bound(element.Value));
            })),
            BsonArray array => new BsonArray(array.Select(Bound)),
            _ => node
        };
        var pipeline = new List<BsonDocument>(visibleSource);
        foreach (var stage in stages)
        {
            if (stage is not BsonDocument document || document.ElementCount != 1)
                throw new MongoNativeReadRefusedException("Each MongoDB native read stage is a document with exactly one stage operator.");
            pipeline.Add((BsonDocument)Bound(document));
        }
        pipeline.Add(new BsonDocument("$project", new BsonDocument { { "_id", 0 }, { "id", "$HolonId" } }));
        pipeline.Add(new BsonDocument("$limit", maximumResults + 1));
        var options = new AggregateOptions { Collation = Collation.Simple, MaxTime = TimeSpan.FromSeconds(30), BatchSize = 16, AllowDiskUse = false };
        using var cursor = await _dbContext.Holon.AggregateAsync<BsonDocument>(pipeline, options, cancellationToken).ConfigureAwait(false);
        var ids = new List<Guid>();
        while (await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))
            foreach (var row in cursor.Current)
            {
                if (ids.Count >= maximumResults) throw new MongoNativeReadRefusedException("The native read returned more than the requested maximum rows.");
                Guid parsed;
                if (!row.TryGetValue("id", out var id)
                    || !(id.IsGuid ? (parsed = id.AsGuid) != Guid.Empty : id.IsString && Guid.TryParse(id.AsString, out parsed)))
                    throw new MongoNativeReadRefusedException("The native read removed or altered the holon identity.");
                ids.Add(parsed);
            }
        return ids;
    }
}

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

/// <summary>Q59: a MongoDB routine body that is malformed, escapes its visible source, writes or runs code.</summary>
public sealed class MongoNativeRoutineRefusedException : Exception
{
    public string Code { get; }
    public MongoNativeRoutineRefusedException(string code, string message, Exception cause = null) : base(message, cause) { Code = code; }
}

public partial class HolonRepository
{
    // Stages and operators that reach other collections or documents, write, run server-side code or read server state.
    private static readonly HashSet<string> RefusedRoutineOperators = new(StringComparer.Ordinal)
    {
        "$lookup","$graphLookup","$unionWith","$function","$accumulator","$where","$documents","$collStats","$indexStats",
        "$currentOp","$listSessions","$listLocalSessions","$planCacheStats","$changeStream","$changeStreamSplitLargeEvent",
        "$listSearchIndexes","$search","$searchMeta","$vectorSearch","$queryStats","$listSampledQueries","$shardedDataDistribution",
        "$listClusterCatalog","$listCatalog","$internalInhibitOptimization"
    };
    private static readonly HashSet<string> WriteRoutineStages = new(StringComparer.Ordinal) { "$out", "$merge" };

    /// <summary>Q59 MongoDB: a reviewed aggregation pipeline. A holon-reading routine's stages run after the caller's
    /// mandatory visibility source stages on the Holon collection; a holon-free routine is a database aggregate whose
    /// first stage is <c>$documents</c>. Parameters are bound through the aggregate command's <c>let</c> variables
    /// (<c>$$name</c>), never substituted into the pipeline. Writes, lookups into other data and server-side code are
    /// refused before anything runs.</summary>
    internal async Task<CosmicNativeRoutinePacket> ExecuteNativeRoutineAsync(IReadOnlyList<BsonDocument> visibleSource,
        CosmicNativeRoutineInvocation invocation, IClientSessionHandle held, TimeSpan? remaining, CancellationToken cancellationToken)
    {
        var holonFree = visibleSource == null;
        var variables = new BsonDocument();
        // let values are aggregation expressions: "$field" or "$$var" text would be evaluated, so every
        // value is wrapped in $literal and reaches the server as data only.
        foreach (var parameter in invocation.Parameters)
            variables[parameter.Key] = new BsonDocument("$literal", parameter.Value switch
            {
                Guid id => new BsonString(id.ToString("D")),
                string text => new BsonString(text),
                bool flag => BsonBoolean.Create(flag),
                int number => new BsonInt32(number),
                long number => new BsonInt64(number),
                double number => (BsonValue)new BsonDouble(number),
                _ => throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_PARAMETERS_INVALID", "Unsupported MongoDB routine parameter type.")
            });
        var rowsPipeline = invocation.Body.Rows == null ? null : Compose(invocation.Body.Rows);
        var outPipeline = invocation.Body.Out == null ? null : Compose(invocation.Body.Out);
        var duration = remaining ?? TimeSpan.FromSeconds(30);
        if (duration <= TimeSpan.Zero) throw new TimeoutException("The MongoDB routine deadline expired.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(duration);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        AggregateOptions Options()
        {
            var left = duration - elapsed.Elapsed;
            if (left <= TimeSpan.Zero) throw new TimeoutException("The MongoDB routine deadline expired.");
            return new AggregateOptions { Collation = Collation.Simple, MaxTime = TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds)),
                BatchSize = 16, AllowDiskUse = false, Let = variables };
        }
        using var owned = held == null && !holonFree ? await OpenCqlReadSessionAsync(true, null, deadline.Token).ConfigureAwait(false) : null;
        var session = held ?? owned;
        ConcreteReadOwner concrete = holonFree ? null : await CaptureConcreteReadOwnerAsync(session, Options, deadline.Token).ConfigureAwait(false);
        async Task<List<IReadOnlyDictionary<string, object>>> Run(List<BsonDocument> pipeline, int limit)
        {
            IAsyncCursor<BsonDocument> cursor;
            if (holonFree)
            {
                var definition = PipelineDefinition<NoPipelineInput, BsonDocument>.Create(pipeline);
                cursor = session == null
                    ? await _dbContext.MongoDB.AggregateAsync(definition, Options(), deadline.Token).ConfigureAwait(false)
                    : await _dbContext.MongoDB.AggregateAsync(session, definition, Options(), deadline.Token).ConfigureAwait(false);
            }
            else
                cursor = await _dbContext.Holon.AggregateAsync<BsonDocument>(session, concrete.Pipeline(MongoRevisionArchiveProjection.Without(pipeline)), Options(), deadline.Token).ConfigureAwait(false);
            var rows = new List<IReadOnlyDictionary<string, object>>();
            using (cursor)
                while (rows.Count < limit && await cursor.MoveNextAsync(deadline.Token).ConfigureAwait(false))
                    foreach (var document in cursor.Current)
                    {
                        if (rows.Count >= limit) break;
                        var row = new Dictionary<string, object>(StringComparer.Ordinal);
                        foreach (var element in document)
                            row[element.Name] = Native(element.Value, element.Name);
                        rows.Add(new ReadOnlyDictionary<string, object>(row));
                    }
            return rows;
        }
        var rows = rowsPipeline == null ? new List<IReadOnlyDictionary<string, object>>() : await Run(rowsPipeline, invocation.MaximumRows + 1).ConfigureAwait(false);
        if (rows.Count > invocation.MaximumRows)
            throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_LIMIT", "The routine returned more than the requested rows.");
        IReadOnlyDictionary<string, object> outValues = null;
        if (outPipeline != null)
        {
            var outRows = await Run(outPipeline, 2).ConfigureAwait(false);
            if (outRows.Count != 1) throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_RESULT_SHAPE_INVALID", "A MongoDB out body returns exactly one document.");
            outValues = outRows[0];
        }
        var command = string.Join("\n", new[] { rowsPipeline, outPipeline }.Where(pipeline => pipeline != null)
            .Select(pipeline => new BsonArray(pipeline).ToJson()));
        return new CosmicNativeRoutinePacket(rows.AsReadOnly(), outValues, command);

        List<BsonDocument> Compose(string text)
        {
            BsonArray stages;
            try { stages = BsonSerializer.Deserialize<BsonArray>(text); }
            catch (Exception cause) { throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_REFUSED", "A MongoDB routine body is a JSON array of aggregation stages.", cause); }
            if (stages.Count == 0 || stages.Count > 32) throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_REFUSED", "A MongoDB routine body has one to 32 stages.");
            var pipeline = holonFree ? new List<BsonDocument>() : new List<BsonDocument>(visibleSource);
            for (var index = 0; index < stages.Count; index++)
            {
                if (stages[index] is not BsonDocument stage || stage.ElementCount != 1)
                    throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_REFUSED", "Each MongoDB routine stage is a document with exactly one stage operator.");
                var name = stage.GetElement(0).Name;
                if (WriteRoutineStages.Contains(name))
                    throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_WRITE_REFUSED", "The routine writes through " + name + "; writes go through the owned write path.");
                if (holonFree && index == 0)
                {
                    if (name != "$documents") throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_REFUSED", "A holon-free MongoDB routine starts with a $documents stage and reads no collection.");
                    Inspect(stage[0]);
                }
                else Inspect(stage);
                pipeline.Add(stage);
            }
            return pipeline;
        }
        static void Inspect(BsonValue node)
        {
            switch (node)
            {
                case BsonDocument document:
                    foreach (var element in document)
                    {
                        if (RefusedRoutineOperators.Contains(element.Name) || WriteRoutineStages.Contains(element.Name))
                            throw new MongoNativeRoutineRefusedException(WriteRoutineStages.Contains(element.Name) ? "COSMIC_ROUTINE_WRITE_REFUSED" : "COSMIC_ROUTINE_REFUSED",
                                "The routine uses the refused MongoDB operator " + element.Name + ".");
                        Inspect(element.Value);
                    }
                    break;
                case BsonArray array: foreach (var item in array) Inspect(item); break;
                case BsonJavaScript: throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_REFUSED", "MongoDB routines run no server-side JavaScript.");
            }
        }
    }

    private static object Native(BsonValue value, string name) => value switch
    {
        BsonNull or BsonUndefined => null,
        BsonString text => text.Value,
        BsonBoolean flag => flag.Value,
        BsonInt32 number => number.Value,
        BsonInt64 number => number.Value,
        BsonDouble number => number.Value,
        BsonDecimal128 number => (decimal)number.Value,
        BsonBinaryData binary when binary.SubType == BsonBinarySubType.UuidStandard => binary.ToGuid(GuidRepresentation.Standard),
        BsonBinaryData binary when binary.SubType == BsonBinarySubType.UuidLegacy => binary.ToGuid(GuidRepresentation.CSharpLegacy),
        _ => throw new MongoNativeRoutineRefusedException("COSMIC_ROUTINE_RESULT_SHAPE_INVALID", "The routine value '" + name + "' is not a scalar.")
    };
}

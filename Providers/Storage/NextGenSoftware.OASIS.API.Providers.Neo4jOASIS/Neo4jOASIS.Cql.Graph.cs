using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    // Read committed is the native guarantee. All graph commands stay in this
    // transaction; no public loader or second session can change the read owner.
    private static async Task<IReadOnlyList<IHolon>> ReadCqlChildrenAsync(
        CosmicQueryChildSelection selection,IAsyncTransaction transaction,NeoCqlReadBudget budget)
    {
        var rows=new List<IHolon>();
        var parent=selection.ParentId;
        var type=selection.ChildType;
        var members=selection.MemberIds;
        var batches=members==null?1:(members.Count+CosmicQueryExpression.MaximumMembershipValues-1)/CosmicQueryExpression.MaximumMembershipValues;
        for(var batch=0;batch<batches;batch++)
        {
            budget.Check();
            var query=CosmicQuery<Holon>.Create().Where(child=>child.ParentHolonId==parent);
            if(selection.ReadAccess!=null)query=query.WithReadAccess(selection.ReadAccess);
            if(type!=HolonType.All)query=query.Where(child=>child.HolonType==type);
            if(members!=null)
            {
                var selected=members.Skip(batch*CosmicQueryExpression.MaximumMembershipValues)
                    .Take(CosmicQueryExpression.MaximumMembershipValues).ToArray();
                query=query.Where(child=>selected.Contains(child.Id));
            }
            if(query.IsError)throw new InvalidDataException(query.Message);
            var translator=new NeoCqlTranslator();
            var predicate=string.Join(" AND ",query.Result.Predicates.Select(translator.Translate));
            var remaining=selection.MaximumNodes-rows.Count;
            translator.Parameters.Add("schema",NeoCqlProjection.SchemaVersion);
            translator.Parameters.Add("parent",parent.ToString("D"));
            translator.Parameters.Add("limit",remaining+1);
            var source="MATCH (parent:Holon)-[edge:HAS_CHILD]->(h:Holon) WHERE toLower(parent.Id)=$parent "
                +"WITH h,count(edge) AS incoming "
                +"OPTIONAL MATCH (h)-[p:HAS_CQL_PROJECTION]->(h) "
                +"WITH h,incoming,collect(p) AS projections "
                +"WITH h,head(projections) AS p,incoming=1 AND size(projections)=1 AS uniqueProjection "
                +"WITH h,p,coalesce(uniqueProjection AND p.SchemaVersion=$schema AND p.f_Id=toLower(h.Id) "
                +"AND p.f_ParentHolonId=$parent AND h.SnapshotJson IS NOT NULL "
                +"AND coalesce(p.ProviderRevisionId,'')=coalesce(h.ProviderRevisionId,''),false) AS valid ";
            // Invalid native relationships/projections cannot disappear behind a
            // type/member predicate. The valid branch performs native selection.
            var text="CALL { "+source+"WHERE NOT valid RETURN h.Id AS id,h.ProviderRevisionId AS revision,false AS valid,null AS snapshot LIMIT 1 "
                +"UNION ALL "+source+"WHERE valid AND ("+predicate+") WITH h,p ORDER BY p.f_Id LIMIT $limit "
                +"RETURN h.Id AS id,h.ProviderRevisionId AS revision,true AS valid,"
                +"CASE WHEN size(h.SnapshotJson)<=2097152 THEN h.SnapshotJson ELSE null END AS snapshot "
                +"} RETURN id,revision,valid,snapshot ORDER BY valid ASC,toLower(id) ASC";
            budget.Check();
            var cursor=await transaction.RunAsync(text,translator.Parameters).ConfigureAwait(false);
            var chunk=await ReadCqlRowsAsync(cursor,remaining,budget).ConfigureAwait(false);
            rows.AddRange(chunk);
        }
        return rows.AsReadOnly();
    }

    private static async Task<IReadOnlyList<IHolon>> ReadCqlRowsAsync(IResultCursor cursor,int maximumRows,NeoCqlReadBudget budget, CosmicEntityCompositionOptions entityOptions=null, Action<long> observeEntityCount=null,int? maximumEntityInputRows=null,
        List<IHolon> joinedChildren=null)
    {
        var rows=new List<IHolon>();
        var inputProofOwner=entityOptions==null ? null : new NeoCqlEntityInputProof(entityOptions,maximumEntityInputRows);
        var countSeen=false;
        while(await cursor.FetchAsync().ConfigureAwait(false))
        {
            budget.Check();
            var row=cursor.Current;
            if(row.Keys.Contains("traversalCycle") && row["traversalCycle"].As<bool>())throw new InvalidDataException("Neo4j descendant traversal encountered a cycle.");
            if(row.Keys.Contains("traversalLimit") && row["traversalLimit"].As<bool>())throw new NeoCqlLimitException("Neo4j descendant traversal exceeds its visited-node budget.");
            if(!row["valid"].As<bool>())throw new InvalidDataException("Neo4j CQL relationship/projection ownership or schema is invalid.");
            var inputProof = entityOptions != null && row["entityInput"].As<bool>();
            if (observeEntityCount != null && !inputProof)
            {
                if (countSeen || !row.Keys.Contains("entityCount") || row["entityCount"] is not long count
                    || count<0 || count>(maximumEntityInputRows??entityOptions.MaximumInputRows))
                    throw new InvalidDataException("Entity count requires one exact bounded native integer acknowledgement.");
                countSeen=true; observeEntityCount(count); continue;
            }
            if(!inputProof && rows.Count>=maximumRows)throw new NeoCqlLimitException("Neo4j CQL exceeds its declared node/result limit.");
            var snapshot=row["snapshot"].As<string>();
            if (inputProof)
            {
                inputProofOwner.Observe(row);continue;
            }
            budget.Reserve(snapshot);
            rows.Add(ReadCqlCanonicalSnapshot(row,snapshot));
            if(joinedChildren!=null)
            {
                // A join-fetch row carries its authorized direct children from the same command.
                if(row["children"] is not IList<object> children)throw new InvalidDataException("Neo4j join fetch returned a root without its child list.");
                foreach(var item in children)
                {
                    budget.Check();
                    if(item is not IReadOnlyDictionary<string,object> child)throw new InvalidDataException("Neo4j join-fetch child is not a record map.");
                    var childSnapshot=child["snapshot"].As<string>();
                    budget.Reserve(childSnapshot);
                    joinedChildren.Add(ReadCqlCanonicalSnapshot(child,childSnapshot));
                }
            }
        }
        budget.Check();
        if (observeEntityCount != null && !countSeen)
            throw new InvalidDataException("Entity count acknowledgement is missing.");
        return rows.AsReadOnly();
    }

    private sealed class NeoCqlEntityInputProof(CosmicEntityCompositionOptions options,int? maximumRows=null)
    {
        private int rows;private long bytes;
        internal void Observe(IRecord record)=>Observe(record.Values);
        internal void Observe(IReadOnlyDictionary<string,object> record)
        {
            if(record["traversalLimit"] is true)throw new NeoCqlLimitException("Entity source exceeded its protected traversal/work bound.");
            if(record["traversalCycle"] is true || record["valid"] is not true)
                throw new InvalidDataException("Entity source ownership/traversal proof is invalid.");
            var snapshot=record["snapshot"].As<string>();
            if(snapshot==null)throw new NeoCqlLimitException("Entity source record exceeds its native payload bound.");
            bytes=checked(bytes+Encoding.UTF8.GetByteCount(snapshot));
            if(++rows>(maximumRows??options.MaximumInputRows) || bytes>options.MaximumInputPayloadBytes)
                throw new NeoCqlLimitException("Entity source exceeds its row/payload budget.");
            _=ReadCqlCanonicalSnapshot(record,snapshot);
        }
    }

    private static IHolon ReadCqlCanonicalSnapshot(IRecord row,string snapshot)=>ReadCqlCanonicalSnapshot(row.Values,snapshot);
    private static IHolon ReadCqlCanonicalSnapshot(IReadOnlyDictionary<string,object> row,string snapshot)
    {
        var holon=StoredRecordJson.DeserializeStoredHolon(snapshot);
        if(!Guid.TryParse(row["id"].As<string>(),out var id) || holon.Id!=id)
            throw new InvalidDataException("Neo4j CQL snapshot identity differs from its native identity.");
        var physical=row["revision"].As<string>();var revision=Guid.Empty;
        if(physical!=null && !Guid.TryParse(physical,out revision))throw new InvalidDataException("Neo4j CQL native revision is invalid.");
        if(CosmicConcurrency.GetProviderRevisionId(holon,Core.Enums.ProviderType.Neo4jOASIS)!=revision)
            throw new InvalidDataException("Neo4j CQL snapshot and native revision observations disagree.");
        CosmicConcurrency.SetProviderRevisionId(holon,Core.Enums.ProviderType.Neo4jOASIS,revision);
        holon.IsNewHolon=false;return holon;
    }

    private sealed class NeoCqlReadBudget : IDisposable
    {
        private readonly Stopwatch elapsed=Stopwatch.StartNew();
        private readonly CancellationToken cancellation;
        private readonly int maximumBytes;
        private readonly CancellationTokenSource deadline;
        internal CancellationToken Token => deadline.Token;
        internal bool IsTimedOut => deadline.IsCancellationRequested && !cancellation.IsCancellationRequested;
        private long bytes;
        internal NeoCqlReadBudget(int maximumBytes,CancellationToken cancellation)
        {
            this.maximumBytes=maximumBytes;
            this.cancellation=cancellation;
            deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
        }
        public void Dispose() => deadline.Dispose();
        internal void Check()
        {
            cancellation.ThrowIfCancellationRequested();
            if(IsTimedOut || elapsed.Elapsed>=TimeSpan.FromSeconds(30))throw new NeoCqlTimeoutException();
        }
        private static readonly Encoding ProjectionUtf8 = new UTF8Encoding(false, true);
        internal void ReserveProjection(IReadOnlyList<object> cells)
        {
            Check();
            bytes += 16;
            foreach (var value in cells)
            {
                Check();
                try { bytes += 16 + (value is string text ? ProjectionUtf8.GetByteCount(text) : 16); }
                catch (EncoderFallbackException cause) { throw new InvalidDataException("Projection string is not valid UTF-8.", cause); }
                if (bytes > maximumBytes) throw new NeoCqlLimitException("Neo4j projection exceeds its detached payload budget.");
            }
        }

        internal void Reserve(string snapshot)
        {
            Check();
            if(snapshot==null)throw new NeoCqlLimitException("Neo4j CQL record exceeds its payload budget.");
            var size=Encoding.UTF8.GetByteCount(snapshot);
            bytes+=size;
            if(size>8*1024*1024 || bytes>maximumBytes)throw new NeoCqlLimitException("Neo4j CQL exceeds its cumulative payload budget.");
        }
    }
    internal sealed class NeoCqlLimitException(string message):Exception(message);
    private sealed class NeoCqlTimeoutException():Exception("Neo4j CQL exceeded its cumulative native deadline.");
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

// Private physical owner. No capability is enrolled until repository, receipt,
// archive, outbox and legacy entry points all use the same captured layout.
internal sealed class MongoConcreteTypeStorage
{
    internal const string CatalogCollection="CosmicConcreteTypeCatalog";
    private readonly IMongoDatabase database;
    private readonly IClientSessionHandle session;
    internal bool OwnsTransaction(IClientSessionHandle candidate) => ReferenceEquals(session, candidate) && session.IsInTransaction;
    private readonly CosmicStorageIdentity identity;
    private readonly IReadOnlyDictionary<string,Guid> collectionUuids;
    private readonly Func<AggregateOptions> options;
    private readonly CancellationToken token;
    private const string RootCollection="Holon";
    private static readonly string[] EnvelopeFields={"_id","_t","HolonId","HolonType","ParentHolonId",
        "CreatedByAvatarId","ModifiedByAvatarId","DeletedByAvatarId","CreatedDate","ModifiedDate","DeletedDate",
        "CreatedDateExactUtcTicks","ModifiedDateExactUtcTicks","DeletedDateExactUtcTicks","ProviderRevisionId","Version","VersionId","PreviousVersionId",
        "VersionSeal","PreviousVersionSeal","VersionSealKeyId","IsActive","IsDeleted","IsPublic",
        "ProviderUniqueStorageKey","PreviousVersionProviderUniqueStorageKey","CreatedProviderType","CreatedOASISType",
        "InstanceSavedOnProviderType","CosmicCqlMembership"};
    // Captured collection UUIDs are cached briefly so every write does not repeat the listCollections round trip.
    // This is safe because the UUIDs are never trusted on their own: AcquireCollectionAsync asserts each one inside
    // the write transaction (find with collectionUUID), so a dropped or recreated collection fails closed and also
    // evicts the cached entry. The key holds the endpoint, database and the exact names asked for, so a new partition
    // misses; only a complete result (every requested name found) is cached.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string,(IReadOnlyDictionary<string,Guid> Map,long ExpiresTicks)> namespaceCache=new(StringComparer.Ordinal);
    private static readonly long NamespaceCacheTtlTicks=TimeSpan.FromSeconds(60).Ticks;
    private const int NamespaceCacheMaxEntries=64;
    private static string NamespaceCachePrefix(IMongoDatabase database)
    {
        var servers=string.Join(",",database.Client.Settings.Servers.Select(server=>server.ToString()).OrderBy(server=>server,StringComparer.Ordinal));
        return servers+"|"+database.DatabaseNamespace.DatabaseName+"|";
    }
    internal static void InvalidateNamespaceCache(IMongoDatabase database)
    {
        var prefix=NamespaceCachePrefix(database);
        foreach(var key in namespaceCache.Keys)if(key.StartsWith(prefix,StringComparison.Ordinal))namespaceCache.TryRemove(key,out _);
    }
    internal static async Task<IReadOnlyDictionary<string,Guid>> CaptureNamespacesAsync(IMongoDatabase database,CancellationToken token)
    {
        if(database==null)throw new ArgumentNullException(nameof(database));
        // This metadata discovery grants no layout authority. The complete
        // canonical catalog and each acquired UUID are validated on the held
        // owner below; concurrent enrollment fails closed rather than truncating.
        var names=new HashSet<string>(new[]{RootCollection,CatalogCollection},StringComparer.Ordinal);long bytes=0;var count=0;
        using(var descriptors=await database.GetCollection<BsonDocument>(CatalogCollection).FindAsync(FilterDefinition<BsonDocument>.Empty,
            new FindOptions<BsonDocument>{Limit=65,BatchSize=16,MaxTime=TimeSpan.FromSeconds(30)},token).ConfigureAwait(false))
        while(await descriptors.MoveNextAsync(token).ConfigureAwait(false))foreach(var entry in descriptors.Current)
        {
            if(++count>64||!entry.GetValue("ManifestJson",BsonNull.Value).IsString)throw new InvalidDataException("The concrete metadata inventory is malformed.");
            var encoded=entry["ManifestJson"].AsString;bytes+=System.Text.Encoding.UTF8.GetByteCount(encoded);if(bytes>8388608)throw new MongoCqlLimitException();
            var parsed=CosmicConcreteTypeManifest.Parse(encoded);if(parsed.IsError||parsed.Result==null)throw new InvalidDataException("The concrete metadata descriptor is invalid.");
            foreach(var partition in parsed.Result.Partitions)names.Add(partition.Name);
        }
        // Unrelated native user tables, including tpc_-prefixed names, are not
        // owned by this catalog and do not participate in its namespace checks.
        if (names.Count > 4098)
            throw new InvalidDataException("A bounded physical native collection UUID inventory is required.");
        var cacheKey=NamespaceCachePrefix(database)+string.Join(",",names.OrderBy(name=>name,StringComparer.Ordinal));
        if(namespaceCache.TryGetValue(cacheKey,out var cached)&&DateTime.UtcNow.Ticks<cached.ExpiresTicks)return cached.Map;

        var result = new Dictionary<string, Guid>(StringComparer.Ordinal);
        async Task ReadNamespacesAsync(BsonValue nameFilter)
        {
            using var cursor = await database.ListCollectionsAsync(new ListCollectionsOptions
            {
                Filter = new BsonDocument("name", nameFilter)
            }, token).ConfigureAwait(false);
            while (await cursor.MoveNextAsync(token).ConfigureAwait(false))
            foreach (var entry in cursor.Current)
            {
                if (entry.GetValue("name", BsonNull.Value) is not BsonString name || !names.Contains(name.Value)
                    || entry.GetValue("type", BsonNull.Value) != "collection"
                    || entry.GetValue("info", BsonNull.Value) is not BsonDocument info
                    || info.GetValue("uuid", BsonNull.Value) is not BsonBinaryData uuid
                    || uuid.SubType != BsonBinarySubType.UuidStandard)
                    throw new InvalidDataException("A bounded physical native collection UUID inventory is required.");
                var value = uuid.ToGuid(GuidRepresentation.Standard);
                if (value == Guid.Empty || !result.TryAdd(name.Value, value))
                    throw new InvalidDataException("The physical concrete namespace identity is empty or duplicated.");
            }
        }

        try
        {
            await ReadNamespacesAsync(new BsonDocument("$in", new BsonArray(names))).ConfigureAwait(false);
        }
        catch (MongoCommandException error) when (error.Code == 8000 && result.Count == 0)
        {
            // Atlas can reject the multi-name filter. Exact-name lookups retain
            // full UUID metadata and leave transactional UUID admission intact.
            foreach (var name in names)
                await ReadNamespacesAsync(new BsonString(name)).ConfigureAwait(false);
        }

        var map = new System.Collections.ObjectModel.ReadOnlyDictionary<string, Guid>(result);
        if (result.Count == names.Count)
        {
            if (namespaceCache.Count >= NamespaceCacheMaxEntries) namespaceCache.Clear();
            namespaceCache[cacheKey] = (map, DateTime.UtcNow.Ticks + NamespaceCacheTtlTicks);
        }
        return map;
    }
    internal MongoConcreteTypeStorage(IMongoDatabase database,IClientSessionHandle session,
        CosmicStorageIdentity identity,IReadOnlyDictionary<string,Guid> collectionUuids,
        Func<AggregateOptions> options,CancellationToken token)
    {
        this.database=database??throw new ArgumentNullException(nameof(database));
        this.session=session??throw new ArgumentNullException(nameof(session));
        if(!session.IsInTransaction&&session.Options.Snapshot!=true)
            throw new InvalidOperationException("Concrete storage requires the already-held native snapshot or transaction.");
        this.identity=identity??throw new ArgumentNullException(nameof(identity));
        this.collectionUuids=collectionUuids??throw new ArgumentNullException(nameof(collectionUuids));
        this.options=options??throw new ArgumentNullException(nameof(options));this.token=token;
    }
    private static BsonDocument L(BsonValue value)=>new("$literal",value);
    private static BsonDocument O(string op,params BsonValue[] values)=>new(op,new BsonArray(values));
    private static BsonDocument T(BsonValue value)=>new("$type",value);
    private static BsonDocument C(BsonValue condition,BsonValue yes,BsonValue no)=>O("$cond",condition,yes,no);
    private static BsonDocument Field(BsonValue document,string name)
        =>new("$getField",new BsonDocument{{"field",L(name)},{"input",C(O("$eq",T(document),L("object")),document,new BsonDocument())}});
    private static BsonValue Pairs(BsonValue row)
    {
        var metadata=Field(row,"MetaData");
        return C(O("$eq",T(metadata),L("object")),new BsonDocument("$objectToArray",metadata),
            C(O("$eq",T(metadata),L("array")),new BsonDocument("$map",new BsonDocument{
                {"input",metadata},{"as","legacy"},{"in",new BsonDocument{
                    {"k",O("$arrayElemAt","$$legacy",0)},{"v",O("$arrayElemAt","$$legacy",1)}}}}),new BsonArray()));
    }
    private static BsonValue RoutePairs(BsonValue row)
        =>new BsonDocument("$filter",new BsonDocument{{"input",Pairs(row)},{"as","entry"},
            {"cond",O("$eq",new BsonDocument("$toLower","$$entry.k"),L(CosmicConcreteTypeRoute.MetadataKey))}});
    private static BsonValue HasMarker(BsonValue row)=>O("$gt",new BsonDocument("$size",RoutePairs(row)),0);
    private static BsonValue Matches(BsonValue row,CosmicConcreteTypeRoute route)
    {
        var marker=Field(Field(row,"MetaData"),CosmicConcreteTypeRoute.MetadataKey);
        var shape=O("$and",O("$eq",new BsonDocument("$size",RoutePairs(row)),1),
            O("$eq",T(Field(row,"MetaData")),L("object")),O("$eq",T(marker),L("object")));
        var expected=O("$and",O("$eq",new BsonDocument("$size",new BsonDocument("$objectToArray",marker)),5),
            O("$in",T(Field(marker,"format")),L(new BsonArray{"int","long"})),O("$eq",Field(marker,"format"),1),
            O("$eq",Field(marker,"manifest"),L(route.ManifestFingerprint)),O("$eq",Field(marker,"partition"),L(route.PartitionName)),
            O("$eq",Field(marker,"contract"),L(route.ContractIdentity)),O("$eq",Field(marker,"fingerprint"),L(route.Fingerprint)));
        return C(shape,expected,false);
    }
    private async Task AcquireCollectionAsync(string name)
    {
        if(!collectionUuids.TryGetValue(name,out var uuid)||uuid==Guid.Empty)
            throw new InvalidDataException("An explicitly captured concrete collection UUID is absent.");
        BsonDocument response;
        try
        {
            response=await database.RunCommandAsync<BsonDocument>(session,new BsonDocument{
                {"find",name},{"collectionUUID",new BsonBinaryData(uuid,GuidRepresentation.Standard)},
                {"filter",new BsonDocument("$expr",false)},{"singleBatch",true},{"limit",1}},ReadPreference.Primary,token).ConfigureAwait(false);
        }
        catch(MongoCommandException)
        {
            // A stale or mismatched UUID (dropped or recreated collection) fails closed; never reuse the cached entry.
            InvalidateNamespaceCache(database);
            throw;
        }
        if(response["cursor"]["id"]!=0||response["cursor"]["firstBatch"].AsBsonArray.Count!=0)
            throw new InvalidDataException("Concrete namespace acquisition returned an invalid outcome.");
    }
    internal async Task<CosmicConcreteTypeCatalog> ReadCatalogAsync()
    {
        await HolonRepository.ValidateReplicaStorageBindingAsync(database,session,identity,token,"COSMIC_CONCRETE_STORAGE_BINDING").ConfigureAwait(false);
        using var cursor=await database.GetCollection<BsonDocument>(CatalogCollection).FindAsync(session,
            FilterDefinition<BsonDocument>.Empty,new FindOptions<BsonDocument>{Limit=65,BatchSize=16,MaxTime=options().MaxTime},token).ConfigureAwait(false);
        var manifests=new List<CosmicConcreteTypeManifest>();long bytes=0;
        while(await cursor.MoveNextAsync(token).ConfigureAwait(false))foreach(var entry in cursor.Current)
        {
            if(manifests.Count>=CosmicConcreteTypeCatalog.MaximumManifests||entry.ElementCount!=4
                ||entry.GetValue("StorageBinding",BsonNull.Value)!=identity.BindingFingerprint)
                throw new InvalidDataException("The concrete catalog entry is malformed or belongs to another store.");
            var json=entry["ManifestJson"].AsString;bytes+=System.Text.Encoding.UTF8.GetByteCount(json);
            if(bytes>8388608)throw new MongoCqlLimitException();
            var parsed=CosmicConcreteTypeManifest.Parse(json);
            if(parsed.IsError||parsed.Result==null||parsed.Result.RootContractIdentity!=entry["_id"].AsString
                ||parsed.Result.Fingerprint!=entry["ManifestFingerprint"].AsString||parsed.Result.ToJson()!=json)
                throw new InvalidDataException("The concrete catalog entry is not canonical.");
            manifests.Add(parsed.Result);
        }
        var catalog=new CosmicConcreteTypeCatalog(identity,manifests);
        foreach(var route in catalog.Routes)await AcquireCollectionAsync(route.PartitionName).ConfigureAwait(false);
        return catalog;
    }
    private void Bound(CosmicConcreteTypeCatalog catalog)
    {if(catalog==null||catalog.StorageIdentity.BindingFingerprint!=identity.BindingFingerprint)throw new InvalidDataException("The concrete catalog belongs to another native store.");}
    private static bool EnvelopePath(string name)=>EnvelopeFields.Any(field=>name==field||name.StartsWith(field+".",StringComparison.Ordinal));
    private static bool EnvelopePartialFilter(BsonDocument filter,int depth=0)
    {
        if(depth>16||filter.ElementCount>32)return false;
        foreach(var field in filter)
        {
            if(field.Name is "$and" or "$or" or "$nor")
            {
                if(field.Value is not BsonArray terms||terms.Count==0||terms.Count>32
                    ||terms.Any(term=>term is not BsonDocument clause||!EnvelopePartialFilter(clause,depth+1)))return false;
            }
            else if(field.Name.StartsWith("$",StringComparison.Ordinal)||!EnvelopePath(field.Name))return false;
        }
        return true;
    }
    internal async Task<CosmicConcreteTypeRegistration> RegisterWithinOwnerAsync(CosmicConcreteTypeManifest manifest,
        IReadOnlyCollection<BsonDocument> capturedRootIndexes)
    {
        if(manifest==null||capturedRootIndexes==null)throw new ArgumentNullException(nameof(manifest));
        if(!session.IsInTransaction)throw new InvalidOperationException("Concrete registration requires its explicit native write owner.");
        var catalog=await ReadCatalogAsync().ConfigureAwait(false);
        var prior=catalog.Manifests.SingleOrDefault(item=>item.RootContractIdentity==manifest.RootContractIdentity);
        if(prior!=null)
        {
            if(prior.Fingerprint!=manifest.Fingerprint)throw new InvalidOperationException("An enrolled hierarchy cannot be silently remapped or backfilled.");
            await ValidateIntegrityAsync(catalog).ConfigureAwait(false);
            return new CosmicConcreteTypeRegistration(catalog,manifest.Fingerprint,false);
        }
        foreach(var index in capturedRootIndexes)
        {
            if(!index.TryGetValue("key",out var key)||!key.IsBsonDocument)
                throw new InvalidDataException("A complete native root index descriptor is required.");
            if(key.AsBsonDocument.Names.Any(name=>!EnvelopePath(name))
                ||index.TryGetValue("partialFilterExpression",out var partial)&&(partial is not BsonDocument predicate||!EnvelopePartialFilter(predicate)))
                throw new NotSupportedException("Existing business index keys or business-dependent partial filters require explicit cross-partition index migration before concrete registration.");
        }
        var next=new CosmicConcreteTypeCatalog(identity,catalog.Manifests.Concat(new[]{manifest}));
        var declared=new BsonDocument("$anyElementTrue",new BsonArray{new BsonDocument("$map",new BsonDocument{
            {"input",Pairs("$$ROOT")},{"as","entry"},{"in",O("$and",O("$eq","$$entry.k",L(manifest.DiscriminatorMetadataKey)),
                O("$in","$$entry.v",L(new BsonArray(manifest.Partitions.Select(part=>part.DiscriminatorValue)))))}})});
        var existing=O("$and",new BsonDocument("$not",new BsonArray{HasMarker("$$ROOT")}),
            declared);
        if(await CountAsync(RootCollection,new[]{new BsonDocument("$match",new BsonDocument("$expr",existing))}).ConfigureAwait(false)!=0)
            throw new NotSupportedException("Existing flat hierarchy rows require an explicit physical migration; registration never moves them.");
        foreach(var partition in manifest.Partitions)
        {
            if(collectionUuids.ContainsKey(partition.Name))throw new InvalidDataException("Existing unenrolled concrete namespaces cannot be adopted.");
            await database.CreateCollectionAsync(session,partition.Name,cancellationToken:token).ConfigureAwait(false);
        }
        await database.GetCollection<BsonDocument>(CatalogCollection).InsertOneAsync(session,new BsonDocument{
            {"_id",manifest.RootContractIdentity},{"ManifestFingerprint",manifest.Fingerprint},
            {"ManifestJson",manifest.ToJson()},{"StorageBinding",identity.BindingFingerprint}},cancellationToken:token).ConfigureAwait(false);
        // Only the explicit registration owner may create namespaces. The outer
        // owner publishes this acknowledgment after its one durable commit.
        return new CosmicConcreteTypeRegistration(next,manifest.Fingerprint,true);
    }
    // Hydration is native and precedes business predicates, ordering, count and
    // paging. $lookup works under the existing transaction; $unionWith does not.
    internal IReadOnlyList<BsonDocument> HydratedPrefix(CosmicConcreteTypeCatalog catalog)
    {
        Bound(catalog);var stages=new List<BsonDocument>();
        foreach(var route in catalog.Routes)
        {
            const string slot="__cosmicConcretePayload";
            stages.Add(new BsonDocument("$lookup",new BsonDocument{{"from",route.PartitionName},
                {"let",new BsonDocument{{"locator","$$ROOT"},{"nativeId","$_id"}}},
                {"pipeline",new BsonArray{
                    new BsonDocument("$match",new BsonDocument("$expr",O("$and",Matches("$$locator",route),O("$eq","$_id","$$nativeId")))),
                    new BsonDocument("$limit",2)}},{"as",slot}}));
            stages.Add(new BsonDocument("$replaceWith",C(Matches("$$ROOT",route),
                O("$arrayElemAt","$"+slot,0),"$$ROOT")));
            stages.Add(new BsonDocument("$unset",slot));
        }
        if(stages.Sum(stage=>stage.ToBson().Length)>1048576)throw new MongoCqlLimitException();
        return stages.AsReadOnly();
    }
    internal IReadOnlyList<BsonDocument> WrapPipeline(IEnumerable<BsonDocument> pipeline,CosmicConcreteTypeCatalog catalog)
    {
        Bound(catalog);var expanded=RewritePipeline(pipeline,catalog,true,0);long stages=0;
        var pending=new Stack<(BsonValue Value,int Depth)>();foreach(var stage in expanded)pending.Push((stage,0));
        while(pending.Count!=0)
        {
            var item=pending.Pop();if(item.Depth>90)throw new MongoCqlLimitException();
            if(item.Value is BsonDocument doc)foreach(var field in doc){if(field.Name.StartsWith("$",StringComparison.Ordinal)&&++stages>10000)throw new MongoCqlLimitException();pending.Push((field.Value,item.Depth+1));}
            else if(item.Value is BsonArray array)foreach(var value in array)pending.Push((value,item.Depth+1));
        }
        if(new BsonDocument("pipeline",new BsonArray(expanded)).ToBson().Length>1048576)throw new MongoCqlLimitException();
        return expanded.AsReadOnly();
    }
    private List<BsonDocument> RewritePipeline(IEnumerable<BsonDocument> source,CosmicConcreteTypeCatalog catalog,bool root,int depth)
    {
        if(depth>16)throw new MongoCqlLimitException();
        var result=root?HydratedPrefix(catalog).ToList():new List<BsonDocument>();
        foreach(var original in source)
        {
            token.ThrowIfCancellationRequested();var stage=original.DeepClone().AsBsonDocument;
            if(stage.ElementCount!=1)throw new InvalidDataException("A captured native pipeline stage has an invalid shape.");
            var element=stage.GetElement(0);
            if(element.Name=="$lookup"&&element.Value is BsonDocument lookup)
            {
                var from=lookup.GetValue("from",BsonNull.Value);var holons=from.IsString&&from.AsString==RootCollection;
                if(holons||lookup.Contains("pipeline"))
                {
                    var nested=lookup.GetValue("pipeline",new BsonArray());if(nested is not BsonArray steps)throw new InvalidDataException("A captured native lookup pipeline is malformed.");
                    lookup["pipeline"]=new BsonArray(RewritePipeline(steps.Select(step=>step.AsBsonDocument),catalog,holons,depth+1));
                }
            }
            else if(element.Name=="$facet"&&element.Value is BsonDocument facets)
            {
                foreach(var branch in facets.Elements.ToArray())
                {
                    if(branch.Value is not BsonArray steps)throw new InvalidDataException("A captured native facet pipeline is malformed.");
                    facets[branch.Name]=new BsonArray(RewritePipeline(steps.Select(step=>step.AsBsonDocument),catalog,false,depth+1));
                }
            }
            else if(element.Name is "$graphLookup" or "$unionWith")
                throw new NotSupportedException("An uncaptured native graph/union source cannot bypass concrete hydration.");
            result.Add(stage);if(result.Count>1000)throw new MongoCqlLimitException();
        }
        // Traverse only actual stage pipelines; literal data containing operator
        // names is immutable and cannot become query grammar during hydration.
        return result;
    }
    private static BsonValue Envelope(BsonValue row)
        =>new BsonDocument("$arrayToObject",new BsonDocument("$filter",new BsonDocument{
            {"input",new BsonDocument("$objectToArray",row)},{"as","field"},
            {"cond",O("$in","$$field.k",L(new BsonArray(EnvelopeFields)))}}));
    private async Task<long> CountAsync(string collection,IEnumerable<BsonDocument> pipeline)
    {
        var stages=pipeline.Concat(new[]{new BsonDocument("$limit",10001),new BsonDocument("$count","n")}).ToArray();
        using var cursor=await database.GetCollection<BsonDocument>(collection).AggregateAsync<BsonDocument>(session,stages,options(),token).ConfigureAwait(false);
        var values=await cursor.ToListAsync(token).ConfigureAwait(false);if(values.Count>1)throw new InvalidDataException("Invalid native integrity count.");
        return values.Count==0?0:values[0]["n"].ToInt64();
    }
    private async Task<(long Rows,long Bytes)> MeasurePayloadAsync(string collection)
    {
        var stages=new[]{new BsonDocument("$limit",10001),new BsonDocument("$group",new BsonDocument{
            {"_id",BsonNull.Value},{"n",new BsonDocument("$sum",1)},
            {"bytes",new BsonDocument("$sum",new BsonDocument("$bsonSize","$$ROOT"))}})};
        using var cursor=await database.GetCollection<BsonDocument>(collection).AggregateAsync<BsonDocument>(session,stages,options(),token).ConfigureAwait(false);
        var values=await cursor.ToListAsync(token).ConfigureAwait(false);if(values.Count>1)throw new InvalidDataException("Invalid native payload measurement.");
        return values.Count==0?(0L,0L):(values[0]["n"].ToInt64(),values[0]["bytes"].ToInt64());
    }
    internal async Task ValidateIntegrityAsync(CosmicConcreteTypeCatalog catalog)
    {
        Bound(catalog);
        var accepted=catalog.Routes.Count==0?new BsonBoolean(false):(BsonValue)new BsonDocument("$or",new BsonArray(catalog.Routes.Select(route=>Matches("$$ROOT",route))));
        var extraFields=new BsonDocument("$filter",new BsonDocument{
            {"input",new BsonDocument("$objectToArray","$$ROOT")},{"as","field"},
            {"cond",new BsonDocument("$not",new BsonArray{O("$in","$$field.k",L(new BsonArray(EnvelopeFields.Concat(new[]{"MetaData"}))))})}});
        var locatorOnly=O("$and",O("$eq",new BsonDocument("$size",Pairs("$$ROOT")),1),O("$eq",new BsonDocument("$size",extraFields),0));
        if(await CountAsync(RootCollection,new[]{new BsonDocument("$match",new BsonDocument("$expr",O("$and",HasMarker("$$ROOT"),
            new BsonDocument("$not",new BsonArray{O("$and",accepted,locatorOnly)}))))}).ConfigureAwait(false)!=0)
            throw new InvalidDataException("A concrete locator is unknown, malformed or still duplicates business data.");
        long records=0,bytes=0;
        foreach(var route in catalog.Routes)
        {
            var measured=await MeasurePayloadAsync(route.PartitionName).ConfigureAwait(false);
            records=checked(records+measured.Rows);bytes=checked(bytes+measured.Bytes);
            if(records>10000||bytes>67108864)throw new MongoCqlLimitException();
            var manifest=catalog.Manifests.Single(item=>item.Fingerprint==route.ManifestFingerprint);
            var partition=manifest.Partitions.Single(part=>part.Name==route.PartitionName);
            const string slot="__cosmicConcreteLocator";
            var join=new BsonDocument("$lookup",new BsonDocument{{"from",RootCollection},{"localField","_id"},{"foreignField","_id"},{"as",slot}});
            var locator=O("$arrayElemAt","$"+slot,0);
            var rowWithoutScratch=new BsonDocument("$arrayToObject",new BsonDocument("$filter",new BsonDocument{
                {"input",new BsonDocument("$objectToArray","$$ROOT")},{"as","field"},{"cond",O("$ne","$$field.k",L(slot))}}));
            var discriminator=Field(Field("$$ROOT","MetaData"),manifest.DiscriminatorMetadataKey);
            var valid=C(O("$eq",new BsonDocument("$size","$"+slot),1),O("$and",Matches(locator,route),Matches("$$ROOT",route),
                O("$eq",discriminator,L(partition.DiscriminatorValue)),O("$eq",Envelope(locator),Envelope(rowWithoutScratch))),false);
            if(await CountAsync(route.PartitionName,new[]{join,new BsonDocument("$match",new BsonDocument("$expr",new BsonDocument("$not",new BsonArray{valid})))}).ConfigureAwait(false)!=0)
                throw new InvalidDataException("A concrete payload differs from its global identity, parent, permissions or revision.");
            var missing=new BsonDocument("$lookup",new BsonDocument{{"from",route.PartitionName},{"localField","_id"},{"foreignField","_id"},{"as",slot}});
            if(await CountAsync(RootCollection,new[]{new BsonDocument("$match",new BsonDocument("$expr",Matches("$$ROOT",route))),missing,
                new BsonDocument("$match",new BsonDocument("$expr",O("$ne",new BsonDocument("$size","$"+slot),1)))}).ConfigureAwait(false)!=0)
                throw new InvalidDataException("A concrete locator has no unique complete physical payload.");
        }
    }
    internal async Task MoveWrittenPayloadAsync(CosmicConcreteTypeWriteCapture capture,Guid logicalId,BsonDocument full)
    {
        if(capture==null||!capture.Routes.TryGetValue(logicalId,out var requested))throw new InvalidDataException("A trusted selected concrete write capture is required.");
        var catalog=capture.Catalog;
        Bound(catalog);if(!session.IsInTransaction)throw new InvalidOperationException("Concrete writes require the existing native write transaction.");
        var route=catalog.Resolve(requested);var id=full.GetValue("_id",BsonNull.Value);if(id.IsBsonNull)throw new InvalidDataException("The full native payload has no global native identity.");
        var metadata=full.GetValue("MetaData",BsonNull.Value);
        if(!metadata.IsBsonDocument||!metadata.AsBsonDocument.TryGetValue(CosmicConcreteTypeRoute.MetadataKey,out var marker)
            ||!marker.IsBsonDocument||marker.AsBsonDocument.ElementCount!=5
            ||marker.AsBsonDocument.GetValue("fingerprint",BsonNull.Value)!=route.Fingerprint
            ||marker.AsBsonDocument.GetValue("manifest",BsonNull.Value)!=route.ManifestFingerprint
            ||marker.AsBsonDocument.GetValue("partition",BsonNull.Value)!=route.PartitionName
            ||marker.AsBsonDocument.GetValue("contract",BsonNull.Value)!=route.ContractIdentity
            ||marker.AsBsonDocument.GetValue("format",BsonNull.Value)!=1
            ||!(marker.AsBsonDocument.GetValue("format",BsonNull.Value).IsInt32||marker.AsBsonDocument.GetValue("format",BsonNull.Value).IsInt64)
            ||full.GetValue("HolonId",BsonNull.Value)!=logicalId.ToString("D"))
            throw new InvalidDataException("The full authorized payload does not carry its captured concrete route.");
        await database.GetCollection<BsonDocument>(route.PartitionName).ReplaceOneAsync(session,new BsonDocument("_id",id),full,
            new ReplaceOptions{IsUpsert=true},token).ConfigureAwait(false);
        var locator=new BsonDocument(full.Elements.Where(field=>EnvelopeFields.Contains(field.Name,StringComparer.Ordinal))
            .Select(field=>new BsonElement(field.Name,field.Value.DeepClone())));
        locator.Add("MetaData",new BsonDocument(CosmicConcreteTypeRoute.MetadataKey,marker.DeepClone()));
        var result=await database.GetCollection<BsonDocument>(RootCollection).ReplaceOneAsync(session,new BsonDocument("_id",id),locator,
            new ReplaceOptions{IsUpsert=false},token).ConfigureAwait(false);
        if(result.MatchedCount!=1)throw new InvalidDataException("The concrete global locator was not replaced under the held owner.");
    }
    internal async Task DeletePayloadAsync(CosmicConcreteTypeWriteCapture capture,Guid logicalId,BsonValue nativeId)
    {
        if(capture==null||!capture.Routes.TryGetValue(logicalId,out var requested))throw new InvalidDataException("A trusted selected concrete deletion capture is required.");
        var catalog=capture.Catalog;
        Bound(catalog);if(!session.IsInTransaction)throw new InvalidOperationException("Concrete deletion requires the existing native write transaction.");
        var route=catalog.Resolve(requested);var result=await database.GetCollection<BsonDocument>(route.PartitionName)
            .DeleteOneAsync(session,new BsonDocument("_id",nativeId),cancellationToken:token).ConfigureAwait(false);
        if(result.DeletedCount!=1)throw new InvalidDataException("The selected full concrete payload was absent during hard deletion.");
    }
}

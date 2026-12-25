using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Bson.Serialization;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    // Explicit operation-owned source. It borrows the existing snapshot/session;
    // it never commits, disposes, reconnects, or stores state on the repository.
    internal sealed class ConcreteReadOwner
    {
        internal readonly MongoConcreteTypeStorage Storage;
        internal readonly CosmicConcreteTypeCatalog Catalog;
        internal ConcreteReadOwner(MongoConcreteTypeStorage storage,CosmicConcreteTypeCatalog catalog)
        {Storage=storage;Catalog=catalog;}
        // A source with nothing enrolled: reads run exactly as ordinary native reads.
        internal static readonly ConcreteReadOwner Unenrolled=new ConcreteReadOwner(null,null);
        internal bool HasManifests=>Catalog!=null&&Catalog.Manifests.Count!=0;
        internal BsonDocument[] Pipeline(IEnumerable<BsonDocument> pipeline)
            =>!HasManifests?pipeline.ToArray():Storage.WrapPipeline(pipeline,Catalog).ToArray();
    }

    private async Task<ConcreteReadOwner> CaptureConcreteReadOwnerAsync(IClientSessionHandle session,
        Func<AggregateOptions> options,CancellationToken token,
        IReadOnlyList<CosmicConcreteTypeManifest> required=null,bool skipWhenUnenrolled=false)
    {
        // CQL reads only. With no enrolled concrete type there is no layout to
        // prove, and the identity, namespace and integrity commands of a capture
        // must not become a condition of an ordinary read.
        if(skipWhenUnenrolled&&session!=null&&!session.IsInTransaction&&(required==null||required.Count==0)
            &&!await HasEnrolledConcreteTypesAsync(token).ConfigureAwait(false))
            return ConcreteReadOwner.Unenrolled;
        if(session==null||!session.IsInTransaction&&session.Options.Snapshot!=true)
            throw new InvalidOperationException("Concrete source admission requires the exact native snapshot owner.");
        var database=NativeTransactionDatabase;
        var identity=await ReadHeldStorageIdentityAsync(session,token).ConfigureAwait(false);
        var namespaces=await MongoConcreteTypeStorage.CaptureNamespacesAsync(database,token).ConfigureAwait(false);
        var storage=new MongoConcreteTypeStorage(database,session,identity,namespaces,options,token);
        var catalog=await storage.ReadCatalogAsync().ConfigureAwait(false);
        if(required!=null)foreach(var manifest in required)
        {
            var enrolled=catalog.Manifests.SingleOrDefault(item=>item.RootContractIdentity==manifest.RootContractIdentity);
            if(enrolled==null||enrolled.Fingerprint!=manifest.Fingerprint)
                throw new InvalidDataException("The captured concrete query manifest is not enrolled in this native source.");
        }
        // This is a whole native-layout proof, before ANY caller filter/window,
        // including empty windows. It is not replica collection completeness.
        await storage.ValidateIntegrityAsync(catalog).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();return new ConcreteReadOwner(storage,catalog);
    }

    internal Task<bool> HasEnrolledConcreteTypesAsync(CancellationToken token)
        =>NativeTransactionDatabase.GetCollection<BsonDocument>(MongoConcreteTypeStorage.CatalogCollection)
            .Find(FilterDefinition<BsonDocument>.Empty,new FindOptions{MaxTime=TimeSpan.FromSeconds(30)}).Limit(1).AnyAsync(token);

    // Snapshot ownership only when the command or an enrolled concrete source
    // needs it; an ordinary read uses an ordinary session.
    private async Task<IClientSessionHandle> OpenCqlReadSessionAsync(bool requiresSnapshot,
        IReadOnlyList<CosmicConcreteTypeManifest> required,CancellationToken token)
    {
        var snapshot=requiresSnapshot||required!=null&&required.Count!=0
            ||await HasEnrolledConcreteTypesAsync(token).ConfigureAwait(false);
        return await _dbContext.MongoClient.StartSessionAsync(
            snapshot?new ClientSessionOptions{Snapshot=true,CausalConsistency=false}:new ClientSessionOptions(),token).ConfigureAwait(false);
    }

    // Enrollment racing an ordinary read must refuse the locator stub, never return it.
    private static void RefuseUnenrolledLocator(Entities.Holon native)
    {
        var route=CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon{Id=native.HolonId,MetaData=native.MetaData});
        if(route.IsError||route.Result!=null)
            throw new InvalidDataException("An ordinary MongoDB read cannot hydrate a native concrete locator.",route.Exception);
    }

    private async Task<IAsyncCursor<BsonDocument>> AggregateConcreteSourceAsync(IClientSessionHandle session,
        IEnumerable<BsonDocument> pipeline,AggregateOptions options,CancellationToken token,bool includeHistory=false)
    {
        if(options==null)throw new ArgumentNullException(nameof(options));
        var source=await CaptureConcreteReadOwnerAsync(session,()=>options,token).ConfigureAwait(false);
        return await _dbContext.Holon.AggregateAsync<BsonDocument>(session,source.Pipeline(includeHistory?pipeline:MongoRevisionArchiveProjection.Without(pipeline)),options,token).ConfigureAwait(false);
    }

    internal Task<List<BsonDocument>> ReadCapturedHolonDocumentsAsync(FilterDefinition<Entities.Holon> filter,
        int maximumRows,CancellationToken cancellationToken=default,Action<CosmicStorageIdentity> concreteSource=null,bool includeHistory=false)
        =>WithinCapturedHolonReadAsync(async owner=>
        {
            var rows=await owner.ReadDocumentsAsync(filter,maximumRows,includeHistory).ConfigureAwait(false);
            if(owner.ConcreteStorageIdentity!=null)concreteSource?.Invoke(owner.ConcreteStorageIdentity);
            return rows;
        },cancellationToken);

    internal async Task<BsonDocument> ReadCapturedPointHolonDocumentAsync(FilterDefinition<Entities.Holon> filter,
        CancellationToken cancellationToken=default,Action<CosmicStorageIdentity> concreteSource=null,bool includeHistory=false)
    {
        if(filter==null)throw new ArgumentNullException(nameof(filter));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var typed=_dbContext.Holon;
        var raw=typed.Database.GetCollection<BsonDocument>(typed.CollectionNamespace.CollectionName,typed.Settings);
        var rendered=filter.Render(new RenderArgs<Entities.Holon>(typed.DocumentSerializer,typed.Settings.SerializerRegistry));
        var matches=await raw.Find(rendered, new FindOptions { MaxTime = TimeSpan.FromSeconds(30) })
            .Project<BsonDocument>(includeHistory?new BsonDocument():new BsonDocument(MongoNativeHolonHistory.Field,0)).Limit(2).ToListAsync(deadline.Token).ConfigureAwait(false);
        if(matches.Count>1)throw new NextGenSoftware.OASIS.Common.StorageIdentityAmbiguousException();
        if(matches.Count==0)return null;
        var native=BsonSerializer.Deserialize<Entities.Holon>(matches[0]);
        var marker=CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon{Id=native.HolonId,MetaData=native.MetaData});
        if(marker.IsError)throw new InvalidDataException(marker.Message,marker.Exception);
        // Deterministic native FORMAT dispatch, never a failure fallback. An
        // ordinary single document retains standalone MongoDB support and its
        // one-read behavior. A real locator requires the captured multi-document
        // snapshot and is re-read there; failures cannot return its stub.
        if(marker.Result==null)return matches[0];
        var complete=await ReadCapturedHolonDocumentsAsync(filter,2,deadline.Token,concreteSource,includeHistory).ConfigureAwait(false);
        if(complete.Count>1)throw new NextGenSoftware.OASIS.Common.StorageIdentityAmbiguousException();
        return complete.SingleOrDefault();
    }

    internal sealed class CapturedHolonReadOwner
    {
        private readonly HolonRepository repository;
        private readonly ConcreteReadOwner source;
        private readonly IClientSessionHandle session;
        private readonly Func<AggregateOptions> options;
        private readonly CancellationToken token;
        private long rowsObserved,bytesObserved;
        internal CapturedHolonReadOwner(HolonRepository repository,ConcreteReadOwner source,IClientSessionHandle session,
            Func<AggregateOptions> options,CancellationToken token)
        {this.repository=repository;this.source=source;this.session=session;this.options=options;this.token=token;}
        internal CosmicConcreteTypeCatalog Catalog => source.Catalog;
        internal CosmicStorageIdentity ConcreteStorageIdentity=>source == null || !source.HasManifests ? null : source.Catalog.StorageIdentity;
        internal async Task<List<BsonDocument>> ReadDocumentsAsync(FilterDefinition<Entities.Holon> filter,int maximumRows=10000,bool includeHistory=false)
        {
            if(filter==null)throw new ArgumentNullException(nameof(filter));
            if(maximumRows<1||maximumRows>10000)throw new ArgumentOutOfRangeException(nameof(maximumRows));
            token.ThrowIfCancellationRequested();
            var collection=repository._dbContext.Holon;
            var rendered=filter.Render(new RenderArgs<Entities.Holon>(collection.DocumentSerializer,collection.Settings.SerializerRegistry));
            var pipeline=new[]{new BsonDocument("$match",rendered),new BsonDocument("$limit",maximumRows+1)};
            if(!includeHistory)pipeline=MongoRevisionArchiveProjection.Without(pipeline);
            using var cursor = source == null
                ? await collection.AggregateAsync<BsonDocument>(pipeline, options(), token).ConfigureAwait(false)
                : await collection.AggregateAsync<BsonDocument>(session, source.Pipeline(pipeline), options(), token).ConfigureAwait(false);
            var rows=new List<BsonDocument>();
            while(await cursor.MoveNextAsync(token).ConfigureAwait(false))foreach(var row in cursor.Current)
            {
                if (source == null)
                {
                    var native = BsonSerializer.Deserialize<Entities.Holon>(row);
                    var route = CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon { Id = native.HolonId, MetaData = native.MetaData });
                    if (route.IsError || route.Result != null)
                        throw new InvalidDataException("Standalone MongoDB cannot hydrate a native concrete locator.", route.Exception);
                }
                if(rows.Count>=maximumRows||++rowsObserved>10000)throw new MongoCqlLimitException();
                bytesObserved=checked(bytesObserved+row.ToBson().Length);if(bytesObserved>67108864)throw new MongoCqlLimitException();rows.Add(row);
            }
            return rows;
        }
    }

    internal async Task<TResult> WithinCapturedHolonReadAsync<TResult>(Func<CapturedHolonReadOwner,Task<TResult>> read,
        CancellationToken cancellationToken=default, bool allowStandaloneLegacy = false)
    {
        if(read==null)throw new ArgumentNullException(nameof(read));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var clock=System.Diagnostics.Stopwatch.StartNew();
        AggregateOptions Options()
        {
            deadline.Token.ThrowIfCancellationRequested();var remaining=TimeSpan.FromSeconds(30)-clock.Elapsed;
            if(remaining<=TimeSpan.Zero)throw new MongoCqlGraphTimeoutException();
            return new AggregateOptions{Collation=Collation.Simple,MaxTime=TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)),BatchSize=16,AllowDiskUse=false};
        }
        try
        {
            if (allowStandaloneLegacy)
            {
                if (!await HasEnrolledConcreteTypesAsync(deadline.Token).ConfigureAwait(false))
                {
                    var legacy = await read(new CapturedHolonReadOwner(this, null, null, Options, deadline.Token)).ConfigureAwait(false);
                    deadline.Token.ThrowIfCancellationRequested();
                    return legacy;
                }
                var hello = await _dbContext.MongoClient.GetDatabase("admin").RunCommandAsync<BsonDocument>(
                    new BsonDocument("hello", 1), cancellationToken: deadline.Token).ConfigureAwait(false);
                var replica = hello.TryGetValue("setName", out var setName) && setName.IsString;
                var router = hello.TryGetValue("msg", out var message) && message.IsString && message.AsString == "isdbgrid";
                if (!replica && !router && !hello.Contains("isreplicaset"))
                    throw new InvalidDataException("Standalone MongoDB cannot read an enrolled native concrete source.");
            }
            using var session=await _dbContext.MongoClient.StartSessionAsync(new ClientSessionOptions{Snapshot=true,CausalConsistency=false},deadline.Token).ConfigureAwait(false);
            var source=await CaptureConcreteReadOwnerAsync(session,Options,deadline.Token).ConfigureAwait(false);
            var result=await read(new CapturedHolonReadOwner(this,source,session,Options,deadline.Token)).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();return result;
        }
        catch(OperationCanceledException)when(!cancellationToken.IsCancellationRequested&&deadline.IsCancellationRequested)
        {throw new MongoCqlGraphTimeoutException();}
    }
}

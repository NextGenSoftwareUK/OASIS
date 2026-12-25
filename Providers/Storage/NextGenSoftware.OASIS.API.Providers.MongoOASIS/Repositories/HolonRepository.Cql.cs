using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    // Byte accounting uses the original native payload, including protected carriers.
    // Remove compiler state only at final entity materialization, never before downstream stages.
    private static byte[] CanonicalCqlEntityPayload(BsonDocument row,byte[] observedPayload)
    {
        if(!row.Names.Any(name=>name.StartsWith("__cosmicTypeFragment",StringComparison.Ordinal)))
            return observedPayload;
        var canonical=row.DeepClone().AsBsonDocument;
        foreach(var name in canonical.Names.Where(name=>name.StartsWith("__cosmicTypeFragment",StringComparison.Ordinal)).ToArray())
            canonical.Remove(name);
        return canonical.ToBson();
    }

    internal async Task<IReadOnlyList<IHolon>> ExecuteNativeCqlAsync(MongoCqlCommand command,int maximumResults,CancellationToken cancellationToken,
        MongoCqlJoinFetch joinFetch=null,IReadOnlyList<CosmicConcreteTypeManifest> requiredConcreteTypes=null,
        Action<CosmicStorageIdentity> concreteSource=null)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        AggregateOptions Options()
        {
            deadline.Token.ThrowIfCancellationRequested();
            var remaining=TimeSpan.FromSeconds(30)-elapsed.Elapsed;
            if(remaining<=TimeSpan.Zero)throw new MongoCqlGraphTimeoutException();
            return new AggregateOptions{Collation=Collation.Simple,MaxTime=TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)),BatchSize=16,AllowDiskUse=false};
        }
        try
        {
            using var session=await OpenCqlReadSessionAsync(command.RequiresSnapshot,requiredConcreteTypes,deadline.Token).ConfigureAwait(false);
            var source=await CaptureConcreteReadOwnerAsync(session,Options,deadline.Token,requiredConcreteTypes,skipWhenUnenrolled:true).ConfigureAwait(false);
            if(source.HasManifests)concreteSource?.Invoke(source.Catalog.StorageIdentity);
            return await ReadNativeCqlRowsAsync(command,maximumResults,64*1024*1024,session,Options,deadline.Token,joinFetch:joinFetch,concreteOwner:source).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {throw new MongoCqlGraphTimeoutException();}
    }

    private async Task ValidateNativeEntityStagesAsync(MongoCqlEntityCompositionCommand composition,
        IClientSessionHandle session,Func<AggregateOptions> options,CancellationToken cancellationToken,ConcreteReadOwner concreteOwner=null)
    {
            concreteOwner??=await CaptureConcreteReadOwnerAsync(session,options,cancellationToken,skipWhenUnenrolled:true).ConfigureAwait(false);
            if (session == null) throw new InvalidOperationException("Entity stages require their native snapshot owner.");
            if(composition.Inputs!=null)
            {
                long inputBytes=0;
                foreach(var input in composition.Inputs)
                    await ReadNativeCqlRowsAsync(input.Command,input.MaximumRows,composition.Options.MaximumInputPayloadBytes,
                        session,options,cancellationToken,bytes=>{
                            inputBytes=checked(inputBytes+bytes);
                            if(inputBytes>composition.Options.MaximumInputPayloadBytes)throw new MongoCqlLimitException();
                        },concreteOwner:concreteOwner).ConfigureAwait(false);
            }
            var inputCount = (await ReadNativeCqlRowsAsync(composition.Source, composition.MaximumInputRows,
                composition.Options.MaximumInputPayloadBytes, session, options, cancellationToken,concreteOwner:concreteOwner).ConfigureAwait(false)).Count;
            long work = 0;
            foreach (var stage in composition.Stages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                work = checked(work + inputCount);
                if (work > composition.Options.MaximumStageRows) throw new MongoCqlLimitException();
                inputCount = (await ReadNativeCqlRowsAsync(stage, composition.MaximumInputRows,
                    composition.Options.MaximumInputPayloadBytes, session, options, cancellationToken,concreteOwner:concreteOwner).ConfigureAwait(false)).Count;
            }
    }

    private async Task<IReadOnlyList<IHolon>> ReadNativeCqlRowsAsync(MongoCqlCommand command,int maximumResults,
        int maximumBytes,IClientSessionHandle session,Func<AggregateOptions> options,CancellationToken cancellationToken,
        Action<int> reserveNativeBytes=null,MongoCqlJoinFetch joinFetch=null,ConcreteReadOwner concreteOwner=null)
    {
        if(command.RequiresSnapshot && session==null)
            throw new InvalidOperationException("A guarded native row source requires its admitted snapshot owner.");
        concreteOwner??=await CaptureConcreteReadOwnerAsync(session,options,cancellationToken,command.ConcreteTypeManifests,skipWhenUnenrolled:true).ConfigureAwait(false);
        if(command.EntityComposition != null)
            await ValidateNativeEntityStagesAsync(command.EntityComposition,session,options,cancellationToken,concreteOwner).ConfigureAwait(false);
        if(command.FetchCount==0 && !command.RequiresSnapshot)return Array.Empty<IHolon>();
        if(command.RequiresMembership)
        {
            if(session==null)throw new InvalidOperationException("Mongo relationship validation requires its native snapshot owner.");
            await ValidateCqlMembershipAsync(session,options,cancellationToken).ConfigureAwait(false);
        }
        // The native pipeline owns filtering, exact sort keys, offset and page
        // boundaries. Disk spilling is explicitly disabled to bound resources.
        if(joinFetch!=null)joinFetch.NativeCommands++;
        using var cursor=await _dbContext.Holon.AggregateAsync<BsonDocument>(session,concreteOwner.Pipeline(MongoRevisionArchiveProjection.Without(command.Pipeline)),options(),cancellationToken).ConfigureAwait(false);
        var rows=new List<IHolon>();long bytes=0;
        while(await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))
            foreach(var document in cursor.Current)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if(rows.Count>=maximumResults)throw new MongoCqlLimitException();
                // Every descendant result is a provider-owned envelope. Persisted
                // user field names cannot forge traversal errors or shadow rows.
                var row=document;
                if(command.HasTraversalEnvelope)
                {
                    var error=document["error"].AsInt32;
                    if(error==1)throw new System.IO.InvalidDataException("MongoDB CQL encountered a descendant cycle or conflicting logical identity.");
                    if(error==2)throw new MongoCqlLimitException();
                    if(error!=0)throw new System.IO.InvalidDataException("MongoDB CQL traversal returned an invalid outcome.");
                    row=document["row"].AsBsonDocument;
                }
                if(joinFetch!=null)
                {
                    // The one aggregate carries each root's authorized direct children.
                    if(!row.TryGetValue(MongoCqlTranslator.JoinFetchChildrenField,out var joined) || joined is not BsonArray children)
                        throw new System.IO.InvalidDataException("MongoDB join fetch returned a root without its child array.");
                    row=row.DeepClone().AsBsonDocument;row.Remove(MongoCqlTranslator.JoinFetchChildrenField);
                    foreach(var child in children)
                    {
                        var childPayload=child.AsBsonDocument.ToBson();bytes+=childPayload.Length;
                        if(bytes>maximumBytes)throw new MongoCqlLimitException();
                        joinFetch.Children.Add(DataHelper.ConvertMongoEntityToOASISHolon(BsonSerializer.Deserialize<Entities.Holon>(childPayload),mapChildren:false));
                    }
                }
                var payload=row.ToBson();bytes+=payload.Length;
                if(bytes>maximumBytes)throw new MongoCqlLimitException();
                reserveNativeBytes?.Invoke(payload.Length);
                var native=BsonSerializer.Deserialize<Entities.Holon>(CanonicalCqlEntityPayload(row,payload));
                if(ReferenceEquals(concreteOwner,ConcreteReadOwner.Unenrolled))RefuseUnenrolledLocator(native);
                rows.Add(DataHelper.ConvertMongoEntityToOASISHolon(native,mapChildren:false));
            }
        cancellationToken.ThrowIfCancellationRequested();return rows.AsReadOnly();
    }

    internal async Task<IReadOnlyList<IHolon>> ExecuteNativeCqlWithinTransactionAsync(MongoCqlCommand command,int maximumResults,
        IClientSessionHandle session,Func<TimeSpan> remaining,CancellationToken token,
        IReadOnlyList<CosmicConcreteTypeManifest> requiredConcreteTypes=null,Action<CosmicStorageIdentity> concreteSource=null)
    {
        if(session==null||!session.IsInTransaction)throw new InvalidOperationException("A held MongoDB transaction is required.");
        AggregateOptions Options()
        {
            token.ThrowIfCancellationRequested();var duration=remaining();
            if(duration<=TimeSpan.Zero)throw new MongoCqlGraphTimeoutException();
            return new AggregateOptions{Collation=Collation.Simple,MaxTime=TimeSpan.FromMilliseconds(Math.Ceiling(duration.TotalMilliseconds)),
                BatchSize=16,AllowDiskUse=false};
        }
        var source=await CaptureConcreteReadOwnerAsync(session,Options,token,requiredConcreteTypes).ConfigureAwait(false);
        if(source.HasManifests)concreteSource?.Invoke(source.Catalog.StorageIdentity);
        return await ReadNativeCqlRowsAsync(command,maximumResults,64*1024*1024,session,Options,token,concreteOwner:source).ConfigureAwait(false);
    }
}

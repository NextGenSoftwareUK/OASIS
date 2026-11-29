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
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using DataHelper=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers.DataHelper;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal sealed class ConcreteConditionalInput
    {
        internal readonly ConditionalHolonWriteRequest Request;
        internal readonly IReadOnlyList<PlannedHolonWrite> Nodes;
        internal ConcreteConditionalInput(ConditionalHolonWriteRequest request,IReadOnlyList<PlannedHolonWrite> nodes)
        {Request=request;Nodes=nodes;}
    }

    internal static ConcreteConditionalInput CaptureConcreteConditionalInput(ConditionalHolonWriteRequest request)
    {
        if(request==null)throw new ArgumentNullException(nameof(request));
        var graph=HolonGraphWritePlan.Create(request.Roots,request.SaveChildren,request.Recursive,request.MaxChildDepth,0);
        var privateById=graph.Nodes.ToDictionary(node=>node.Snapshot.Id,node=>node.Snapshot);
        var privateRoots=graph.Roots.Select(root=>graph.Nodes.Single(node=>ReferenceEquals(node.Source,root)).Snapshot).ToArray();
        foreach(var node in graph.Nodes.Where(node=>node.SelectsChildren))
            node.Snapshot.Children=node.SelectedChildIds.Select(id=>(IHolon)privateById[id]).ToList();
        var captured=new ConditionalHolonWriteRequest(request.Write,request.Operation,privateRoots,request.SaveChildren,
            request.Recursive,request.MaxChildDepth,request.SubmittedRelationships);
        if(!graph.Nodes.Select(node=>node.Snapshot.Id).ToHashSet().SetEquals(request.Write.Conditions.Select(item=>item.HolonId)))
            throw new InvalidDataException("The captured input differs from its conditional identities.");
        return new ConcreteConditionalInput(captured,Array.AsReadOnly(graph.Nodes.ToArray()));
    }

    internal sealed class ConcreteWriteObservation
    {
        internal readonly IClientSessionHandle Session;
        internal readonly ConcreteReadOwner Source;
        internal readonly ConditionalHolonWriteRequest Request;
        internal readonly IReadOnlyDictionary<Guid,BsonDocument> Before;
        internal readonly IReadOnlyCollection<Guid> Selected;
        internal readonly BsonDocument Receipt;
        internal bool IsReplay=>Receipt!=null;
        internal CosmicConcreteTypeWriteCapture Capture=>Request.Write.ConcreteTypes;
        internal ConcreteWriteObservation(IClientSessionHandle session,ConcreteReadOwner source,
            ConditionalHolonWriteRequest request,IReadOnlyDictionary<Guid,BsonDocument> before,IReadOnlyCollection<Guid> selected,BsonDocument receipt)
        {Session=session;Source=source;Request=request;Before=before;Selected=selected;Receipt=receipt;}
        internal void Require(IClientSessionHandle session,IAtomicHolonWritePlan plan)
        {
            if(!ReferenceEquals(Session,session)||!session.IsInTransaction||plan==null||plan.OperationId!=Request.Write.OperationId
                ||!Selected.ToHashSet().SetEquals(plan.Nodes.Select(node=>node.Snapshot.Id)))
                throw new InvalidDataException("The concrete write observation belongs to another native owner or selected operation.");
        }
    }

    internal async Task<ConcreteWriteObservation> ObserveConcreteConditionalAsync(ConcreteConditionalInput input,
        IClientSessionHandle session,Func<AggregateOptions> options,CancellationToken token)
    {
        if(input==null)throw new ArgumentNullException(nameof(input));
        if(session==null||!session.IsInTransaction)throw new InvalidOperationException("The exact native write transaction is required.");
        var request=input.Request;var nodes=input.Nodes;var privateRoots=request.Roots;
        var selected=nodes.Select(node=>node.Snapshot.Id).ToArray();
        if(selected.Length==0||selected.Length>10000||!selected.ToHashSet().SetEquals(request.Write.Conditions.Select(item=>item.HolonId)))
            throw new InvalidDataException("The selected native observation differs from its conditional identities.");
        var source=await CaptureConcreteReadOwnerAsync(session,options,token).ConfigureAwait(false);
        var receipt=await NativeTransactionDatabase.GetCollection<BsonDocument>("CosmicWriteReceipt")
            .Find(session,new BsonDocument("_id",request.Write.OperationId.ToString("D")))
            .SingleOrDefaultAsync(token).ConfigureAwait(false);
        var replay=ReadConcreteReceiptCapture(receipt,request);
        var full=new Dictionary<Guid,BsonDocument>();
        var lookup=Builders<Entities.Holon>.Filter.In(row=>row.HolonId,selected).Render(
            new MongoDB.Driver.RenderArgs<Entities.Holon>(_dbContext.Holon.DocumentSerializer,_dbContext.Holon.Settings.SerializerRegistry));
        var pipeline=source.Pipeline(new[]{new BsonDocument("$match",lookup),new BsonDocument("$limit",selected.Length+1)});
        using(var cursor=await _dbContext.Holon.AggregateAsync<BsonDocument>(session,pipeline,options(),token).ConfigureAwait(false))
        {
            long bytes=0;
            while(await cursor.MoveNextAsync(token).ConfigureAwait(false))foreach(var body in cursor.Current)
            {
                bytes=checked(bytes+body.ToBson().Length);if(bytes>67108864)throw new MongoCqlLimitException();
                if(!body.TryGetValue("HolonId",out var raw)||!raw.IsString||!Guid.TryParseExact(raw.AsString,"D",out var id)
                    ||id==Guid.Empty||!selected.Contains(id)||!full.TryAdd(id,body.DeepClone().AsBsonDocument))
                    throw new InvalidDataException("A native selected identity is invalid, unexpected or duplicated.");
            }
        }
        var supplied=request.Write.ConcreteTypes;
        foreach(var capture in new[]{supplied,replay}.Where(item=>item!=null))
        {
            if(capture.Catalog.StorageIdentity.BindingFingerprint!=source.Catalog.StorageIdentity.BindingFingerprint)
                throw new InvalidDataException("A concrete conditional intent belongs to another physical native store.");
            foreach(var route in capture.Routes.Values)source.Catalog.Resolve(route);
        }
        var routes=new Dictionary<Guid,CosmicConcreteTypeRoute>();
        foreach(var node in nodes)
        {
            var id=node.Snapshot.Id;
            var submitted=CosmicConcreteTypeRoute.ReadFrom(node.Snapshot);
            if(submitted.IsError)throw new InvalidDataException(submitted.Message,submitted.Exception);
            CosmicConcreteTypeRoute actual=null;
            if(replay!=null)
            {
                replay.Routes.TryGetValue(id,out actual);
                if(supplied?.Routes.TryGetValue(id,out var proposed)==true&&(actual==null||!actual.SameRoute(proposed)))
                    throw new InvalidDataException("The supplied concrete route differs from its original committed operation.");
            }
            else
            {
                var present=full.TryGetValue(id,out var before);
                if(present)
                {
                    var stored=CosmicConcreteTypeRoute.ReadFrom(ReadFlatCommittedHolonForConcrete(before));
                    if(stored.IsError)throw new InvalidDataException(stored.Message,stored.Exception);
                    actual=stored.Result;
                }
                if(supplied?.Routes.TryGetValue(id,out var proposed)==true)
                {
                    if(present&&(actual==null||!actual.SameRoute(proposed)))
                        throw new InvalidDataException("A stored record cannot implicitly move concrete partitions.");
                    actual=proposed;
                }
            }
            if(actual==null)
            {
                if(submitted.Result!=null)throw new InvalidDataException("Caller metadata cannot authorize a concrete partition.");
                continue;
            }
            actual=source.Catalog.Resolve(actual);
            if(submitted.Result!=null&&!actual.SameRoute(submitted.Result))
                throw new InvalidDataException("The submitted concrete marker differs from its native captured route.");
            node.Snapshot.MetaData=node.Snapshot.MetaData==null?new Dictionary<string,object>()
                :new Dictionary<string,object>(node.Snapshot.MetaData,StringComparer.Ordinal);
            StampConcreteMetadata(node.Snapshot.MetaData,actual,source.Catalog);routes.Add(id,actual);
        }
        ConditionalHolonWriteRequest normalized=request;
        if(routes.Count!=0)
        {
            if(supplied!=null&&supplied.Routes.Keys.Any(id=>!routes.ContainsKey(id)))throw new InvalidDataException("An unselected route entered native intent.");
            var captured=new CosmicConcreteTypeWriteCapture(source.Catalog,routes);
            if(replay!=null&&captured.Fingerprint!=replay.Fingerprint)throw new InvalidDataException("The recovered concrete capture changed.");
            var write=new ConditionalHolonWrite(request.Write.OperationId,request.Write.ActorId,request.Write.Authority,
                request.Write.Conditions,request.Write.ReplicationEnrollment,captured);
            normalized=new ConditionalHolonWriteRequest(write,request.Operation,privateRoots,request.SaveChildren,request.Recursive,
                request.MaxChildDepth,request.SubmittedRelationships);
        }
        else if(supplied!=null||replay!=null)throw new InvalidDataException("A captured concrete intent cannot disappear during normalization.");
        return new ConcreteWriteObservation(session,source,normalized,
            new System.Collections.ObjectModel.ReadOnlyDictionary<Guid,BsonDocument>(full),Array.AsReadOnly(selected),receipt);
    }

    private static IHolon ReadFlatCommittedHolonForConcrete(BsonDocument document)
    {
        var flat=document.DeepClone().AsBsonDocument;
        var children=MongoDB.Bson.Serialization.BsonClassMap.LookupClassMap(typeof(Entities.Holon)).AllMemberMaps
            .Single(member=>member.MemberName==nameof(IHolon.Children)).ElementName;
        flat.Remove(children);
        return DataHelper.ConvertMongoEntityToOASISHolon(MongoDB.Bson.Serialization.BsonSerializer.Deserialize<Entities.Holon>(flat),false);
    }

    private static void StampConcreteMetadata(IDictionary<string,object> metadata,CosmicConcreteTypeRoute route,CosmicConcreteTypeCatalog catalog)
    {
        catalog.Resolve(route);
        var manifest=catalog.Manifests.Single(item=>item.Fingerprint==route.ManifestFingerprint);
        var partition=manifest.Partitions.Single(item=>item.Name==route.PartitionName);
        if(metadata.TryGetValue(manifest.DiscriminatorMetadataKey,out var value))
        {
            var token=Core.Serialization.StoredRecordJson.CaptureOwnedValueToken(value);
            using var parsed=System.Text.Json.JsonDocument.Parse(token.ToString(Newtonsoft.Json.Formatting.None));
            if(parsed.RootElement.ValueKind!=System.Text.Json.JsonValueKind.String||parsed.RootElement.GetString()!=partition.DiscriminatorValue)
                throw new InvalidDataException("The submitted discriminator differs from its enrolled concrete partition.");
        }
        metadata[manifest.DiscriminatorMetadataKey]=partition.DiscriminatorValue;
        metadata[CosmicConcreteTypeRoute.MetadataKey]=route.ToMetadataValue();
    }

    private static void CaptureOrdinaryConcreteRoute(Entities.Holon proposal,Entities.Holon existing,ConcreteReadOwner source,
        IDictionary<Guid,CosmicConcreteTypeRoute> routes)
    {
        var submitted=CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon{Id=proposal.HolonId,MetaData=proposal.MetaData});
        var stored=existing==null?null:CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon{Id=existing.HolonId,MetaData=existing.MetaData});
        if(submitted.IsError||stored?.IsError==true)throw new InvalidDataException("A concrete route marker is malformed.");
        var actual=stored?.Result;
        if(actual==null)
        {
            if(submitted.Result!=null)throw new InvalidDataException("An ordinary write cannot authorize a new concrete route from metadata.");
            return;
        }
        actual=source.Catalog.Resolve(actual);
        if(submitted.Result!=null&&!actual.SameRoute(submitted.Result))throw new InvalidDataException("An ordinary write cannot move a stored concrete record.");
        proposal.MetaData=proposal.MetaData==null?new Dictionary<string,object>():new Dictionary<string,object>(proposal.MetaData,StringComparer.Ordinal);
        StampConcreteMetadata(proposal.MetaData,actual,source.Catalog);routes.Add(proposal.HolonId,actual);
    }

    internal static CosmicConcreteTypeWriteCapture ReadConcreteReceiptCapture(BsonDocument receipt,ConditionalHolonWriteRequest request)
    {
        if(receipt==null||!receipt.Contains("ConcreteTypes"))return null;
        if(receipt.GetValue("_id",BsonNull.Value)!=request.Write.OperationId.ToString("D")
            ||receipt.GetValue("ConcreteActor",BsonNull.Value)!=request.Write.ActorId.ToString("D")
            ||receipt.GetValue("ConcreteAuthority",BsonNull.Value)!=request.Write.Authority.ToString()
            ||receipt.GetValue("ConcreteOperation",BsonNull.Value)!=request.Operation.ToString()
            ||!receipt["ConcreteTypes"].IsString||!receipt.GetValue("Fingerprint",BsonNull.Value).IsString)
            throw new InvalidDataException("The concrete receipt header differs from its original operation.");
        var parsed=CosmicConcreteTypeWriteCapture.Parse(receipt["ConcreteTypes"].AsString);
        if(parsed.IsError||parsed.Result==null)throw new InvalidDataException("The durable concrete capture is invalid.",parsed.Exception);
        return parsed.Result;
    }

    internal static void AddConcreteReceiptCapture(BsonDocument receipt,ConcreteWriteObservation observation)
    {
        if(observation?.Capture==null)return;
        receipt.Add("ConcreteTypes",observation.Capture.ToJson());
        receipt.Add("ConcreteActor",observation.Request.Write.ActorId.ToString("D"));
        receipt.Add("ConcreteAuthority",observation.Request.Write.Authority.ToString());
        receipt.Add("ConcreteOperation",observation.Request.Operation.ToString());
    }
}

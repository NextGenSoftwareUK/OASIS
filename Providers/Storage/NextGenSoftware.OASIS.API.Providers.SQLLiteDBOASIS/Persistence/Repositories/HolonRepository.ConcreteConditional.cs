using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
public partial class HolonRepository
{
    // Only an already integrity-bound receipt can supply this recovery capture.
    // Its caller remains in the receipt-return branch and can never apply it as
    // permission for a new mutation when the current row has been hard deleted.
    private static CosmicConcreteTypeWriteCapture ReadConcreteReceiptCapture(string json,ConditionalHolonWriteRequest request)
    {
        var document=JObject.Parse(json,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
        if(document["format"]?.Type!=JTokenType.Integer||document.Value<int>("format")!=4)return null;
        if(document.Count!=11||document["concrete"]?.Type!=JTokenType.String
            ||document["digest"]?.Type!=JTokenType.String||document.Value<string>("digest")!=ReceiptDigest(document)
            ||document["operationId"]?.Type!=JTokenType.String||document.Value<string>("operationId")!=request.Write.OperationId.ToString("D")
            ||document["actor"]?.Type!=JTokenType.String||document.Value<string>("actor")!=request.Write.ActorId.ToString("D")
            ||document["authority"]?.Type!=JTokenType.String||document.Value<string>("authority")!=request.Write.Authority.ToString()
            ||document["operation"]?.Type!=JTokenType.String||document.Value<string>("operation")!=request.Operation.ToString())
            throw new InvalidDataException("The concrete receipt recovery header is not bound to this original operation.");
        var decoded=CosmicConcreteTypeWriteCapture.Parse(document.Value<string>("concrete"));
        if(decoded.IsError||!decoded.IsLoaded||decoded.Result==null)
            throw new InvalidDataException("The concrete receipt recovery capture is invalid.",decoded.Exception);
        return decoded.Result;
    }

    private ConditionalHolonWriteRequest CaptureConcreteConditionalIntent(ConditionalHolonWriteRequest request,
        PreparedGraph graph,ConcreteReadScope native,IReadOnlyDictionary<string,HolonModel> previous,
        CosmicConcreteTypeWriteCapture replay=null)
        =>CaptureConcreteConditionalIntent(request,graph,native.RequireConcreteCatalog,previous,replay);

    private ConditionalHolonWriteRequest CaptureConcreteConditionalIntent(ConditionalHolonWriteRequest request,
        PreparedGraph graph,Func<CosmicConcreteTypeCatalog> readNativeCatalog,IReadOnlyDictionary<string,HolonModel> previous,
        CosmicConcreteTypeWriteCapture replay)
    {
        if(request==null)throw new ArgumentNullException(nameof(request));
        var supplied=request.Write.ConcreteTypes;
        var models=graph.Models.ToDictionary(model=>Guid.Parse(model.Id));
        CosmicConcreteTypeCatalog catalog=null;
        var routes=new Dictionary<Guid,CosmicConcreteTypeRoute>();
        if(supplied!=null||replay!=null)
        {
            catalog=readNativeCatalog();
            foreach(var capture in new[]{supplied,replay}.Where(value=>value!=null))
            {
                if(capture.Catalog.StorageIdentity.BindingFingerprint!=catalog.StorageIdentity.BindingFingerprint)
                    throw new InvalidDataException("The concrete write capture belongs to another physical native store.");
                foreach(var pair in capture.Routes)catalog.Resolve(pair.Value);
            }
        }
        foreach(var node in graph.Nodes)
        {
            var id=node.Snapshot.Id;
            var submitted=CosmicConcreteTypeRoute.ReadFrom(node.Snapshot);
            if(submitted.IsError)throw new InvalidDataException(submitted.Message,submitted.Exception);
            CosmicConcreteTypeRoute actual=null;
            HolonModel prior=null;
            if(replay!=null)
            {
                replay.Routes.TryGetValue(id,out actual);
                if(supplied?.Routes.TryGetValue(id,out var proposed)==true&&(actual==null||!actual.SameRoute(proposed)))
                    throw new InvalidDataException("The supplied concrete route differs from the original committed operation.");
            }
            else
            {
                previous.TryGetValue(id.ToString(),out prior);
                if(prior!=null)
                {
                    var stored=CosmicConcreteTypeRoute.ReadFrom(GetHolonFromEntity(prior));
                    if(stored.IsError)throw new InvalidDataException(stored.Message,stored.Exception);
                    actual=stored.Result;
                }
                if(supplied?.Routes.TryGetValue(id,out var proposed)==true)
                {
                    if(prior!=null&&(actual==null||!actual.SameRoute(proposed)))
                        throw new InvalidDataException("An existing native row cannot implicitly move concrete partitions.");
                    actual=proposed;
                }
            }
            if(actual==null)
            {
                if(submitted.Result!=null)throw new InvalidDataException("Caller metadata cannot authorize a new concrete route.");
                continue;
            }
            catalog??=readNativeCatalog();actual=catalog.Resolve(actual);
            if(submitted.Result!=null&&!actual.SameRoute(submitted.Result))
                throw new InvalidDataException("The submitted owned concrete route differs from its captured native route.");
            routes.Add(id,actual);
            StampCapturedConcreteValues(node.Snapshot,models[id],actual,catalog);
        }
        if(routes.Count==0)
        {
            if(supplied!=null||replay!=null)throw new InvalidDataException("A concrete capture cannot disappear from its selected intent.");
            return request;
        }
        if(supplied!=null&&supplied.Routes.Keys.Any(id=>!routes.ContainsKey(id)))
            throw new InvalidDataException("The supplied concrete capture contains an unselected native identity.");
        var captured=new CosmicConcreteTypeWriteCapture(catalog,routes);
        if(replay!=null&&captured.Fingerprint!=replay.Fingerprint)
            throw new InvalidDataException("Recovered concrete intent differs from its committed storage binding or selected routes.");
        var write=new ConditionalHolonWrite(request.Write.OperationId,request.Write.ActorId,request.Write.Authority,
            request.Write.Conditions,request.Write.ReplicationEnrollment,captured);
        return new ConditionalHolonWriteRequest(write,request.Operation,request.Roots,request.SaveChildren,
            request.Recursive,request.MaxChildDepth,request.SubmittedRelationships);
    }

    private static void StampCapturedConcreteValues(IHolon snapshot,HolonModel model,CosmicConcreteTypeRoute route,
        CosmicConcreteTypeCatalog catalog)
    {
        catalog.Resolve(route);
        var manifest=catalog.Manifests.Single(value=>value.Fingerprint==route.ManifestFingerprint);
        var partition=manifest.Partitions.Single(value=>value.Name==route.PartitionName);
        snapshot.MetaData??=new();
        if(snapshot.MetaData.Keys.Any(key=>string.Equals(key,CosmicConcreteTypeRoute.MetadataKey,StringComparison.OrdinalIgnoreCase)
            &&key!=CosmicConcreteTypeRoute.MetadataKey))
            throw new InvalidDataException("The reserved concrete route has a noncanonical metadata spelling.");
        if(snapshot.MetaData.TryGetValue(manifest.DiscriminatorMetadataKey,out var discriminator))
        {
            var token=discriminator as JToken??(discriminator==null?JValue.CreateNull():JToken.FromObject(discriminator));
            if(token.Type!=JTokenType.String||(string)token!=partition.DiscriminatorValue)
                throw new InvalidDataException("The selected concrete discriminator differs from its frozen native partition.");
        }
        snapshot.MetaData[manifest.DiscriminatorMetadataKey]=partition.DiscriminatorValue;
        snapshot.MetaData[CosmicConcreteTypeRoute.MetadataKey]=route.ToMetadataValue();
        var metadata=OasisJson.ParseStoredObject(model.MetaDataJson);
        metadata[manifest.DiscriminatorMetadataKey]=partition.DiscriminatorValue;
        metadata[CosmicConcreteTypeRoute.MetadataKey]=route.ToMetadataValue();
        model.MetaDataJson=metadata.ToString(Formatting.None);
    }
}

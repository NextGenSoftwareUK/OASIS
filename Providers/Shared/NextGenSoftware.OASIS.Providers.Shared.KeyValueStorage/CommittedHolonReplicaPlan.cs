using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

public sealed class CommittedHolonReplicaPlan : IAtomicHolonWritePlan
{
    public IReadOnlyList<PlannedHolonWrite> Nodes {get;}
    public IReadOnlyList<Guid> RootIds {get;}
    public IReadOnlyDictionary<Guid,IReadOnlyList<Guid>> ChildIds {get;}
    public string Fingerprint {get;}
    public Guid OperationId {get;}
    public ProviderType Authority {get;}
    public ConditionalHolonOperation Operation {get;}
    public string SourceId {get;}
    public ProviderType SourceAuthority {get;}
    public bool IsInitialBaseline {get;}
    private readonly IReadOnlyDictionary<Guid,string> _content;

    private CommittedHolonReplicaPlan(CommittedHolonReplicaRequest request,ProviderType authority,Action<IHolon> validateSource=null,bool initialBaseline=false,
        CosmicConcreteTypeWriteCapture targetConcreteTypes=null,bool transportOnly=false,string reviewedTargetFingerprint=null)
    {
        ArgumentNullException.ThrowIfNull(request);CosmicConcurrency.ValidateAuthority(authority);
        OperationId=request.OperationId;Authority=authority;Operation=request.Operation;
        SourceId=request.SourceId;SourceAuthority=request.SourceAuthority;
        IsInitialBaseline=initialBaseline;
        if(request.SourceConcreteTypes!=null&&!transportOnly)
        {
            if(targetConcreteTypes==null||targetConcreteTypes.Catalog.StorageIdentity.Authority!=authority
                ||!request.NativeRoutes.Any(route=>route.TargetStorage.BindingFingerprint==targetConcreteTypes.Catalog.StorageIdentity.BindingFingerprint)
                ||targetConcreteTypes.Routes.Count!=request.SourceConcreteTypes.Routes.Count
                ||request.SourceConcreteTypes.Routes.Any(pair=>!targetConcreteTypes.Routes.TryGetValue(pair.Key,out var target)||target.Fingerprint!=pair.Value))
                throw new ArgumentException("Routed replica writes require the actual enrolled target owner's capture before planning; flat storage is unsupported.");
        }
        else if(targetConcreteTypes!=null)
            throw new ArgumentException("A target layout capture cannot introduce unbound replica routing.");
        if(initialBaseline && (request.ActorId==Guid.Empty || Operation!=ConditionalHolonOperation.Save))
            throw new ArgumentException("Replica initialization requires an identified actor and a committed save snapshot.");
        var graph=HolonGraphWritePlan.Create(request.Roots,request.SaveChildren,request.Recursive,request.MaxChildDepth,0,validateSource);
        var content=new Dictionary<Guid,string>();var edges=new Dictionary<Guid,IReadOnlyList<Guid>>();
        var concreteIds=new HashSet<Guid>();
        foreach(var node in graph.Nodes)
        {
            var row=node.Snapshot;
            if(initialBaseline && row.IsDeleted)throw new ArgumentException("Replica initialization cannot resurrect a tombstone.");
            if(node.Source.Id==Guid.Empty || row.Version<1 || row.VersionId==Guid.Empty
                || (row.Version==1 ? row.PreviousVersionId!=Guid.Empty : row.PreviousVersionId==Guid.Empty || row.PreviousVersionId==row.VersionId))
                throw new ArgumentException("Replica content requires committed identities and coherent logical lineage.");
            if(Operation!=ConditionalHolonOperation.Save && (!row.IsDeleted || row.IsActive || row.Version<2))
                throw new ArgumentException("Replica deletion requires a committed versioned tombstone.");
            var sourceToken=CosmicConcurrency.GetProviderRevisionId(row,SourceAuthority);
            if(!sourceToken.HasValue || sourceToken.Value==Guid.Empty || sourceToken.Value==row.VersionId)
                throw new ArgumentException("Replica content requires its committed source provider revision.");
            var marker=CosmicConcreteTypeRoute.ReadFrom(row);
            if(marker.IsError)throw new InvalidDataException("Invalid committed native concrete route.",marker.Exception);
            if(marker.Result!=null)
            {
                if(request.SourceConcreteTypes==null||!request.SourceConcreteTypes.Routes.TryGetValue(row.Id,out var route)
                    ||route!=marker.Result.Fingerprint)
                    throw new InvalidDataException("Committed metadata alone cannot introduce a concrete replica route.");
                if(targetConcreteTypes!=null)
                {
                    var valid=targetConcreteTypes.ValidateSnapshot(row);
                    if(valid.IsError)throw new InvalidDataException(valid.Message,valid.Exception);
                }
                concreteIds.Add(row.Id);
            }
            content.Add(row.Id,CanonicalContent(row,authority));
            edges.Add(row.Id,node.SelectedChildIds);
        }
        if(request.SourceConcreteTypes!=null&&!concreteIds.SetEquals(request.SourceConcreteTypes.Routes.Keys))
            throw new InvalidDataException("Captured concrete delivery routes must cover exactly the selected marked records.");
        Nodes=Array.AsReadOnly(graph.Nodes.ToArray());
        var rootSources=new HashSet<IHolon>(graph.Roots,ReferenceEqualityComparer.Instance);
        RootIds=Array.AsReadOnly(Nodes.Where(node=>rootSources.Contains(node.Source)).Select(node=>node.Snapshot.Id).ToArray());
        ChildIds=new ReadOnlyDictionary<Guid,IReadOnlyList<Guid>>(edges);_content=new ReadOnlyDictionary<Guid,string>(content);
        var intent=new JObject{["format"]=1,["kind"]=initialBaseline ? "committed-holon-replica-initial-baseline":"committed-holon-replica",["source"]=SourceId,
            ["sourceAuthority"]=SourceAuthority.ToString(),["targetAuthority"]=Authority.ToString(),["actor"]=request.ActorId,
            ["operation"]=Operation.ToString(),["roots"]=new JArray(RootIds),["saveChildren"]=request.SaveChildren,
            ["recursive"]=request.Recursive,["depth"]=request.MaxChildDepth,
            ["nodes"]=new JArray(Nodes.Select(node=>new JObject{["record"]=JObject.Parse(content[node.Snapshot.Id]),
                ["children"]=new JArray(edges[node.Snapshot.Id])}))};
        if(request.NativeRoutes.Count > 0)
        {
            intent["format"]=2;
            intent["routes"]=JObject.Parse(HolonReplicationRouteDescriptors.Capture(request.NativeRoutes));
        }
        if(request.SourceConcreteTypes!=null)
        {
            intent["format"]=3;
            intent["concreteTypes"]=JObject.Parse(request.SourceConcreteTypes.ToJson());
            if(targetConcreteTypes!=null || reviewedTargetFingerprint!=null)
                intent["targetConcreteTypes"]=targetConcreteTypes?.Fingerprint ?? reviewedTargetFingerprint;
        }
        Fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(intent).ToString(Formatting.None))));
    }
    /// <summary>The acknowledgement of a delivery the receiver already holds in full, built from the delivered records
    /// and the provider revisions of the receiver's validated head snapshots. Nothing is written. Returns null when a
    /// held snapshot's content differs from the delivery; the receiver then refuses it as a conflict.</summary>
    public List<IHolon> AcknowledgeHeld(IReadOnlyDictionary<Guid,IHolon> heldSnapshots)
    {
        try { foreach(var node in Nodes)ValidateAcknowledgedRecord(heldSnapshots[node.Snapshot.Id]); }
        catch(InvalidDataException) { return null; }
        var records=Nodes.ToDictionary(node=>node.Snapshot.Id,node=>(IHolon)StoredRecordJson.Project<Holon>(node.Snapshot));
        foreach(var pair in records)
        {
            CosmicConcurrency.SetProviderRevisionId(pair.Value,Authority,
                CosmicConcurrency.GetProviderRevisionId(heldSnapshots[pair.Key],Authority)!.Value);
            pair.Value.IsNewHolon=false;
            pair.Value.Children=ChildIds[pair.Key].Select(id=>records[id]).ToList();
        }
        return RootIds.Select(id=>records[id]).ToList();
    }
    /// <summary>Descriptor-bearing transport requires its declared native receiver; unbound apply is forbidden.</summary>
    public static void ValidateNativeDestination(CommittedHolonReplicaRequest request,CosmicStorageIdentity expectedStorage)
    {
        ArgumentNullException.ThrowIfNull(request);
        if(request.NativeRoutes.Count > 0 && (expectedStorage == null ||
            !request.NativeRoutes.Any(route => route.TargetStorage.BindingFingerprint == expectedStorage.BindingFingerprint)))
            throw new ArgumentException("The committed descriptor requires its enrolled transaction-bound native destination.",nameof(expectedStorage));
    }

    // Review computes the same receipt identity from the frozen descriptor. Only
    // the native apply/recovery entry points can resolve and validate the actual catalogue.
    public static (string Fingerprint, IReadOnlyList<Guid> RootIds) ReviewInitialBaseline(
        CommittedHolonReplicaRequest request, ProviderType authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        string targetFingerprint = null;
        if (request.NativeRoutes.Count > 0)
        {
            var target = request.NativeRoutes.Single().TargetStorage;
            if (target.Authority != authority)
                throw new ArgumentException("The enrolled baseline route has a different target authority.");
            targetFingerprint = request.SourceConcreteTypes?.ExpectedReceiverCaptureFingerprint(target);
        }
        var plan = new CommittedHolonReplicaPlan(request, authority, initialBaseline: true,
            transportOnly: true, reviewedTargetFingerprint: targetFingerprint);
        return (plan.Fingerprint, plan.RootIds);
    }

    public static CommittedHolonReplicaRequest CreateInitialBaselineRequest(
        CommittedHolonReplicaRequest original, Guid operationId, string targetId)
    {
        ArgumentNullException.ThrowIfNull(original);
        var route = original.NativeRoutes.Count == 0 ? null : original.NativeRoutes
            .Single(candidate => string.Equals(candidate.TargetId, targetId, StringComparison.Ordinal));
        return new CommittedHolonReplicaRequest(operationId, original.SourceId, original.SourceAuthority,
            original.ActorId, original.Operation, original.Roots, original.SaveChildren, original.Recursive,
            original.MaxChildDepth, route == null ? null : new[] { route }, original.SourceConcreteTypes);
    }

    // The receiver owns native route admission. The dispatcher validates the returned
    // graph against the committed payload in the receiver's authority.
    internal static CommittedHolonReplicaPlan PrepareAcknowledgementValidation(
        CommittedHolonReplicaRequest request, ProviderType authority)
        => new(request, authority, transportOnly: true);

    internal static CommittedHolonReplicaPlan CreateTransport(CommittedHolonReplicaRequest request)
        =>new(request,request.SourceAuthority,transportOnly:true);
    public static CommittedHolonReplicaPlan Create(CommittedHolonReplicaRequest request,ProviderType authority)=>new(request,authority);
    public static CommittedHolonReplicaPlan Create(CommittedHolonReplicaRequest request,ProviderType authority,
        Action<IHolon> validateSource,CosmicConcreteTypeWriteCapture targetConcreteTypes)
        =>new(request,authority,validateSource,targetConcreteTypes:targetConcreteTypes);
    public static CommittedHolonReplicaPlan CreateInitialBaseline(CommittedHolonReplicaRequest request,ProviderType authority,
        Action<IHolon> validateSource,CosmicConcreteTypeWriteCapture targetConcreteTypes)
        =>new(request,authority,validateSource,true,targetConcreteTypes);
    public static CommittedHolonReplicaPlan CreateInitialBaseline(CommittedHolonReplicaRequest request,ProviderType authority,Action<IHolon> validateSource=null)
        =>new(request,authority,validateSource,true);
    public static CommittedHolonReplicaPlan Create(CommittedHolonReplicaRequest request,ProviderType authority,Action<IHolon> validateSource)=>new(request,authority,validateSource);
    public void ValidateAcknowledgedRecord(IHolon record)
    {
        if(!_content.TryGetValue(record.Id,out var expected)
            || PortableValues(JObject.Parse(CanonicalContent(record,Authority))).ToString(Formatting.None)
                !=PortableValues(JObject.Parse(expected)).ToString(Formatting.None))
            throw new InvalidDataException("Replica acknowledgement changed committed logical content, lineage or audit.");
        var token=CosmicConcurrency.GetProviderRevisionId(record,Authority);
        if(!token.HasValue || token.Value==Guid.Empty || token.Value==record.VersionId)
            throw new InvalidDataException("Replica acknowledgement has no valid target-owned provider revision.");
    }
    /// <summary>Versioned portable comparison using the replica acknowledgement owner's
    /// canonical values. Does not change immutable write/receipt fingerprint bytes.</summary>
    public static string PortableContentDigest(IHolon record, ProviderType comparisonTarget)
    {
        ArgumentNullException.ThrowIfNull(record);
        CosmicConcurrency.ValidateAuthority(comparisonTarget);
        var portable = PortableValues(JObject.Parse(CanonicalContent(record, comparisonTarget))).ToString(Formatting.None);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            ConditionalHolonReceiptEvidence.ContentFormat + ":" + comparisonTarget + ":" + portable)));
    }

    // Native keys/revisions and the target's metadata namespace are local observations, not portable logical content.
    private static string CanonicalContent(IHolon record,ProviderType target)
    {
        var values=JObject.Parse(StoredRecordJson.Serialize<IHolon>(record));
        foreach(var field in new[]{"ProviderUniqueStorageKey","PreviousVersionProviderUniqueStorageKey","InstanceSavedOnProviderType"})values.Remove(field);
        if(values["ProviderMetaData"] is JObject providers)
        {
            providers.Property(target.ToString())?.Remove();
            foreach(var provider in providers.Properties().ToArray())
                if(provider.Value is JObject fields)
                {fields.Remove(CosmicConcurrency.ProviderRevisionMetadataKey);if(!fields.Properties().Any())provider.Remove();}
            if(!providers.Properties().Any())values.Remove("ProviderMetaData");
        }
        return Canonical(values).ToString(Formatting.None);
    }
    // Acknowledged values cross CLR/JSON/BSON implementations. Collection implementation
    // type tags are serialization detail; element/custom-object types and values remain bound.
    // Keep the original intent fingerprint bytes unchanged for exact receipt replay.
    private static JToken PortableValues(JToken token)
    {
        if(token is JArray array)return new JArray(array.Select(PortableValues));
        if(token is not JObject obj)return token.DeepClone();
        var type=obj.Value<string>("$type");
        var arrayImplementation=type!=null && IsArrayImplementation(type);
        var dictionary=type!=null && !arrayImplementation && (type.StartsWith("System.Collections.Generic.Dictionary`2[[System.String,",StringComparison.Ordinal)
            || type.StartsWith("System.Collections.ObjectModel.ReadOnlyDictionary`2[[System.String,",StringComparison.Ordinal));
        var sequence=type!=null && (type.StartsWith("System.Collections.Generic.List`1[",StringComparison.Ordinal)
            || type.StartsWith("System.Collections.ObjectModel.ObservableCollection`1[",StringComparison.Ordinal)
            || type.StartsWith("System.Collections.ObjectModel.Collection`1[",StringComparison.Ordinal)
            || type.StartsWith("System.Collections.ObjectModel.ReadOnlyCollection`1[",StringComparison.Ordinal)
            || arrayImplementation);
        if(!dictionary && sequence && obj.Count==2 && obj["$values"] is JArray values)
            return PortableValues(values);
        return new JObject(obj.Properties().Where(property=>!dictionary || property.Name!="$type")
            .OrderBy(property=>property.Name,StringComparer.Ordinal)
            .Select(property=>new JProperty(property.Name,PortableValues(property.Value))));
    }

    private static bool IsArrayImplementation(string type)
    {
        var depth=0;
        for(var index=0;index<type.Length;index++)
        {
            if(type[index]=='[')depth++;
            else if(type[index]==']')depth--;
            else if(type[index]==',' && depth==0)return type.Substring(0,index).EndsWith("[]",StringComparison.Ordinal);
        }
        return type.EndsWith("[]",StringComparison.Ordinal);
    }

    private static JToken Canonical(JToken token)=>token is JObject obj
        ?new JObject(obj.Properties().OrderBy(property=>property.Name,StringComparer.Ordinal).Select(property=>new JProperty(property.Name,Canonical(property.Value))))
        :token is JArray array ? new JArray(array.Select(Canonical)):token.DeepClone();
}

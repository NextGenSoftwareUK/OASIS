using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
public partial class HolonRepository
{
    // Native-owner observation, never a public write grant or a detached cache.
    // Both part mutations consume these exact frozen before-images/receipts.
    private sealed record ConcreteConditionalObservation(SqliteTransaction Owner,ConcreteReadScope Scope,
        ConditionalHolonWriteRequest Request,PreparedGraph Graph,string ReceiptHash,string ReceiptJson,
        IReadOnlyDictionary<string,HolonModel> Before);

    private ConcreteConditionalObservation ObserveConcretePart(SqliteConnection connection,SqliteTransaction owner,
        ConcreteReadScope scope,ConditionalHolonWriteRequest request,CancellationToken token)
    {
        if(request==null)return null;
        token.ThrowIfCancellationRequested();
        var graph=PrepareGraph(request.Roots,request.SaveChildren,request.Recursive,request.MaxChildDepth);
        string hash=null,json=null;
        using(var read=connection.CreateCommand())
        {
            read.Transaction=owner;read.CommandText="SELECT RequestHash,ResultJson FROM CosmicWriteReceipt WHERE OperationId=$id";
            read.Parameters.AddWithValue("$id",request.Write.OperationId.ToString("D"));
            using var reader=read.ExecuteReader();
            if(reader.Read()){hash=reader.GetString(0);json=reader.GetString(1);}
        }
        IReadOnlyDictionary<string,HolonModel> before=null;
        if(json!=null)
        {
            var capture=ReadConcreteReceiptCapture(json,request);
            if(capture!=null)request=CaptureConcreteConditionalIntent(request,graph,scope,null,capture);
        }
        else
        {
            var ids=graph.Models.Select(model=>model.Id).ToArray();
            before=scope.PointRows.AsNoTracking().Where(row=>ids.Contains(row.Id)).ToArray()
                .Select(scope.HydratePoint).ToDictionary(row=>row.Id);
            request=CaptureConcreteConditionalIntent(request,graph,scope,before);
        }
        return new(owner,scope,request,graph,hash,json,before);
    }

    private ConditionalHolonUnitOfWorkRequest NormalizeConcreteUnitOfWork(ConditionalHolonUnitOfWorkRequest request,
        ConcreteReadScope scope,ConcreteConditionalObservation save,ConcreteConditionalObservation delete)
    {
        var captures=new[]{save?.Request.Write.ConcreteTypes,delete?.Request.Write.ConcreteTypes}.Where(value=>value!=null).ToArray();
        if(captures.Length==0)return request;
        var catalog=scope.RequireConcreteCatalog();
        if(captures.Any(value=>value.Catalog.StorageIdentity.BindingFingerprint!=catalog.StorageIdentity.BindingFingerprint))
            throw new InvalidDataException("A mixed concrete write must retain this one actual native storage binding.");
        var routes=captures.SelectMany(value=>value.Routes).ToDictionary(pair=>pair.Key,pair=>pair.Value);
        var capture=new CosmicConcreteTypeWriteCapture(catalog,routes);
        var snapshots=new[]{save,delete}.Where(value=>value!=null).SelectMany(value=>value.Graph.Nodes)
            .ToDictionary(node=>node.Snapshot.Id,node=>node.Snapshot);
        var write=new ConditionalHolonWrite(request.Write.OperationId,request.Write.ActorId,request.Write.Authority,
            request.Write.Conditions,request.Write.ReplicationEnrollment,capture);
        return new ConditionalHolonUnitOfWorkRequest(write,request.Entries.Select(entry=>
            new ConditionalHolonUnitOfWorkEntry(snapshots[entry.Holon.Id],entry.Operation)),request.SubmittedRelationships,request.UniqueKeys);
    }

    private static string ConcreteParentReceipt(ConditionalHolonUnitOfWorkRequest request)
    {
        var json=new JObject{["kind"]=ConditionalHolonUnitOfWorkRequest.ReceiptKind,["save"]=request.SaveOperationId,["delete"]=request.DeleteOperationId};
        if(request.Write.ConcreteTypes!=null){json["format"]=2;json["concrete"]=request.Write.ConcreteTypes.ToJson();}
        return json.ToString(Formatting.None);
    }
    private static bool ValidateConcreteParentReceipt(string json,ConditionalHolonUnitOfWorkRequest request)
    {
        var document=JObject.Parse(json,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
        if(document["kind"]?.Type!=JTokenType.String||document.Value<string>("kind")!=ConditionalHolonUnitOfWorkRequest.ReceiptKind
            ||document["save"]?.Type!=JTokenType.String||document.Value<string>("save")!=request.SaveOperationId.ToString("D")
            ||document["delete"]?.Type!=JTokenType.String||document.Value<string>("delete")!=request.DeleteOperationId.ToString("D"))
            throw new InvalidDataException("The mixed receipt does not bind both original part identities.");
        if(document.Count==3&&document["format"]==null)return true;
        if(document.Count!=5||document["format"]?.Type!=JTokenType.Integer||document.Value<int>("format")!=2
            ||document["concrete"]?.Type!=JTokenType.String||request.Write.ConcreteTypes==null)
            throw new InvalidDataException("The concrete mixed receipt has an invalid envelope.");
        var parsed=CosmicConcreteTypeWriteCapture.Parse(document.Value<string>("concrete"));
        if(parsed.IsError||parsed.Result==null||parsed.Result.Fingerprint!=request.Write.ConcreteTypes.Fingerprint)
            throw new InvalidDataException("The mixed receipt differs from its actual native store or selected captured routes.");
        return false;
    }
}

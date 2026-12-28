using NextGenSoftware.OASIS.API.Core.Queries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    private sealed class SqliteReplicaConflictException(IEnumerable<string> ids)
        :InvalidOperationException("Replica source lineage, local revision or enrollment differs for: "+string.Join(",",ids));

    public OASISResult<IEnumerable<IHolon>> ApplyCommittedHolonReplica(CommittedHolonReplicaRequest request,CancellationToken token)
        =>request==null ? ConditionalError("COSMIC_REPLICA_WRITE_INVALID","A committed replica request is required.")
            :ExecuteAtomicHolonWrite(null,request,token);

    public OASISResult<IEnumerable<IHolon>> ApplyBoundCommittedHolonReplica(CommittedHolonReplicaRequest request,
        CosmicStorageIdentity expectedStorage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expectedStorage);
        return request == null ? ConditionalError("COSMIC_REPLICA_WRITE_INVALID", "A committed replica request is required.")
            : ExecuteAtomicHolonWrite(null, request, token, expectedStorage: expectedStorage);
    }

    public OASISResult<IEnumerable<IHolon>> InitializeCommittedHolonReplica(CommittedHolonReplicaRequest request,CancellationToken token,CosmicStorageIdentity expectedStorage=null)
        =>request==null ? ConditionalError("COSMIC_REPLICA_WRITE_INVALID","A committed source snapshot is required.")
            :ExecuteAtomicHolonWrite(null,request,token,initialReplicaBaseline:true,expectedStorage:expectedStorage);

    /// <summary>A first copy written over a record still held at <paramref name="replacesVersionId"/>.</summary>
    public OASISResult<IEnumerable<IHolon>> RefreshCommittedHolonReplica(CommittedHolonReplicaRequest request,
        CosmicStorageIdentity expectedStorage,Guid replacesVersionId,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expectedStorage);
        return request==null || replacesVersionId==Guid.Empty
            ? ConditionalError("COSMIC_REPLICA_WRITE_INVALID","A committed source snapshot and the replaced version are required.")
            : ExecuteAtomicHolonWrite(null,request,token,initialReplicaBaseline:true,expectedStorage:expectedStorage,
                replacesVersionId:replacesVersionId);
    }

    /// <summary>Returns the acknowledged roots, with the models left as delivered, when every record is already
    /// held exactly as delivered; otherwise prepares the models for writing and returns null.</summary>
    private List<IHolon> PrepareReplicaModels(SqliteConnection connection,SqliteTransaction native,PreparedGraph graph,
        Dictionary<string,HolonModel> persisted,CommittedHolonReplicaPlan plan,CosmicConcreteTypeWriteCapture concrete,
        Guid? replacesVersionId=null)
    {
        var prior=new Dictionary<string,IHolon>();var conflicts=new List<string>();var held=new Dictionary<Guid,IHolon>();
        if(plan.IsInitialBaseline)
        {
            using var formats=connection.CreateCommand();formats.Transaction=native;
            formats.CommandText="SELECT 1 FROM CosmicWriteReceipt WHERE CASE WHEN json_type(ResultJson,'$.graph')='text' "
                +"THEN json_type(json_extract(ResultJson,'$.graph'),'$.nodes') ELSE json_type(ResultJson,'$.nodes') END IS NOT 'array' "
                +"AND json_extract(ResultJson,'$.kind') IS NOT '"+ConditionalHolonUnitOfWorkRequest.ReceiptKind+"' LIMIT 1";
            if(formats.ExecuteScalar()!=null)throw new InvalidDataException("Unrecognized retained receipts cannot establish replica target absence.");
        }
        foreach(var model in graph.Models)
        {
            persisted.TryGetValue(model.Id,out var current);
            if(replacesVersionId.HasValue)
            {
                if(current==null || current.VersionId!=replacesVersionId.Value || current.Version>=model.Version
                    || HasUnfinishedChange(connection,native,model.Id,plan.SourceAuthority))conflicts.Add(model.Id);
                prior.Add(model.Id,current==null ? null:GetHolonFromEntity(current));continue;
            }
            using var command=connection.CreateCommand();command.Transaction=native;
            command.CommandText="SELECT SourceId,SourceAuthority,SnapshotJson,SnapshotDigest,ProviderRevisionId,HardDeleted FROM CosmicReplicaHead WHERE HolonId=$id";
            command.Parameters.AddWithValue("$id",model.Id);
            using var reader=command.ExecuteReader();
            // A change made on a copy is accepted when it was based on exactly the version held here now.
            var basedOnCurrent=!plan.IsInitialBaseline && current!=null && current.VersionId!=Guid.Empty
                && model.PreviousVersionId==current.VersionId && model.Version-1==current.Version;
            if(!reader.Read())
            {
                if(basedOnCurrent){prior.Add(model.Id,GetHolonFromEntity(current));continue;}
                if(plan.IsInitialBaseline)
                {
                    reader.Close();
                    using var previous=connection.CreateCommand();previous.Transaction=native;
                    // Writer reservation already held. Absence of a live row alone
                    // is insufficient: a deleted independent record still has lineage.
                    previous.CommandText="SELECT 1 FROM CosmicHolonRevision WHERE HolonId=$id UNION ALL "
                        +"SELECT 1 FROM CosmicWriteReceipt r,json_each(CASE WHEN json_type(r.ResultJson,'$.graph')='text' "
                        +"THEN json_extract(r.ResultJson,'$.graph') ELSE r.ResultJson END,'$.nodes') n WHERE json_extract(n.value,'$.id')=$id LIMIT 1";
                    previous.Parameters.AddWithValue("$id",model.Id);
                    if(current!=null || previous.ExecuteScalar()!=null)conflicts.Add(model.Id);
                }
                else if(current!=null || model.Version!=1 || model.PreviousVersionId!=Guid.Empty)conflicts.Add(model.Id);
                prior.Add(model.Id,null);continue;
            }
            if(plan.IsInitialBaseline){conflicts.Add(model.Id);continue;}
            var json=reader.GetString(2);
            if(reader.GetString(3)!=ReplicaSnapshotDigest(json))throw new InvalidDataException("Committed replica head checksum is invalid.");
            var stored=StoredRecordJson.DeserializeStored<Holon>(json);
            var revisionText=reader.GetString(4);var hardDeleted=reader.GetInt64(5);
            if(stored==null || stored.Id.ToString()!=model.Id || stored.Version<1 || stored.VersionId==Guid.Empty
                || !Guid.TryParse(revisionText,out var revision) || revision==Guid.Empty
                || CosmicConcurrency.GetProviderRevisionId(stored,ProviderType.SQLLiteDBOASIS)!=revision
                || hardDeleted is not 0 and not 1)
                throw new InvalidDataException("Committed replica head snapshot/revision is inconsistent.");
            prior.Add(model.Id,current==null ? stored:GetHolonFromEntity(current));
            if(plan.Operation!=ConditionalHolonOperation.HardDelete && hardDeleted==0
                && reader.GetString(0)==plan.SourceId && reader.GetString(1)==plan.SourceAuthority.ToString()
                && current!=null && current.VersionId==model.VersionId && current.Version==model.Version
                && stored.VersionId==model.VersionId && stored.Version==model.Version && current.ProviderRevisionId==revision)
                held.Add(stored.Id,stored);
            // The same version under a different revision was rewritten here without a new version: never taken over.
            if(basedOnCurrent && !(current.VersionId==stored.VersionId && current.ProviderRevisionId!=revision))continue;
            if(reader.GetString(0)!=plan.SourceId || reader.GetString(1)!=plan.SourceAuthority.ToString()
                || model.PreviousVersionId!=stored.VersionId || model.Version-1!=stored.Version
                || (hardDeleted==1 ? current!=null : current==null || current.VersionId!=stored.VersionId
                    || current.Version!=stored.Version || current.ProviderRevisionId!=revision))conflicts.Add(model.Id);
        }
        // Different content under the held VersionId is not acknowledged; those records are among the conflicts.
        if(graph.Models.Count!=0 && held.Count==graph.Models.Count && plan.AcknowledgeHeld(held) is { } acknowledged)
            return acknowledged;
        if(conflicts.Count!=0)throw new SqliteReplicaConflictException(conflicts);
        for(var index=0;index<graph.Models.Count;index++)
        {
            var model=graph.Models[index];var previous=prior[model.Id];
            var record=StoredRecordJson.Project<Holon>(plan.Nodes.Single(node=>node.Snapshot.Id.ToString()==model.Id).Snapshot);
            record.ProviderMetaData??=new Dictionary<ProviderType,Dictionary<string,string>>();
            record.ProviderMetaData[ProviderType.SQLLiteDBOASIS]=previous?.ProviderMetaData!=null
                && previous.ProviderMetaData.TryGetValue(ProviderType.SQLLiteDBOASIS,out var local) && local!=null
                ?new Dictionary<string,string>(local):new Dictionary<string,string>();
            record.ProviderUniqueStorageKey??=new Dictionary<ProviderType,string>();
            record.ProviderUniqueStorageKey[ProviderType.SQLLiteDBOASIS]=previous?.ProviderUniqueStorageKey!=null
                && previous.ProviderUniqueStorageKey.TryGetValue(ProviderType.SQLLiteDBOASIS,out var key) ? key:model.Id;
            var prepared=CreateHolonModel(record,record.Id);prepared.ProviderRevisionId=Guid.NewGuid();
            if (concrete?.Routes.TryGetValue(record.Id, out var route) == true)
                StampCapturedConcreteValues(record, prepared, route, concrete.Catalog);
            graph.Models[index]=prepared;
        }
        return null;
    }

    /// <summary>Whether this store still has a change of its own to this record to pass back. Read in the writing
    /// transaction, so a change made after a refill batch started is seen.</summary>
    private static bool HasUnfinishedChange(SqliteConnection connection,SqliteTransaction native,string id,ProviderType destination)
    {
        using var command=connection.CreateCommand();command.Transaction=native;
        var prefix="hyperdrive-target-v2:"+destination+":";
        command.CommandText="SELECT TargetId,PayloadJson FROM CosmicHolonOutbox WHERE DeliveryState<>'Completed' "
            +"AND (TargetId=$unbound OR substr(TargetId,1,length($prefix))=$prefix COLLATE BINARY) AND instr(PayloadJson,$id)>0";
        command.Parameters.AddWithValue("$unbound",HolonReplicationRoutes.TargetId(destination));
        command.Parameters.AddWithValue("$prefix",prefix);
        command.Parameters.AddWithValue("$id",id);
        using var rows=command.ExecuteReader();
        // The text match only narrows the rows read; a record is listed when the delivery writes it.
        while(rows.Read())
            if(HolonDeliveryOrdering.Records(rows.GetString(1),rows.GetString(0)).Contains(Guid.Parse(id)))return true;
        return false;
    }

    private static void WriteReplicaHeads(SqliteConnection connection,SqliteTransaction native,IEnumerable<IHolon> roots,CommittedHolonReplicaPlan plan)
    {
        foreach(var node in HolonGraphWritePlan.Create(roots,true,true,0,0).Nodes)
        {
            var record=node.Snapshot;var json=StoredRecordJson.Serialize(record);
            using var command=connection.CreateCommand();command.Transaction=native;
            command.CommandText="INSERT INTO CosmicReplicaHead(HolonId,SourceId,SourceAuthority,SnapshotJson,SnapshotDigest,ProviderRevisionId,HardDeleted) "
                +"VALUES($id,$source,$authority,$json,$digest,$revision,$deleted) ON CONFLICT(HolonId) DO UPDATE SET "
                +"SourceId=excluded.SourceId,SourceAuthority=excluded.SourceAuthority,SnapshotJson=excluded.SnapshotJson,SnapshotDigest=excluded.SnapshotDigest,"
                +"ProviderRevisionId=excluded.ProviderRevisionId,HardDeleted=excluded.HardDeleted";
            command.Parameters.AddWithValue("$id",record.Id.ToString());command.Parameters.AddWithValue("$source",plan.SourceId);
            command.Parameters.AddWithValue("$authority",plan.SourceAuthority.ToString());command.Parameters.AddWithValue("$json",json);
            command.Parameters.AddWithValue("$digest",ReplicaSnapshotDigest(json));
            command.Parameters.AddWithValue("$revision",CosmicConcurrency.GetProviderRevisionId(record,ProviderType.SQLLiteDBOASIS)!.Value.ToString("D"));
            command.Parameters.AddWithValue("$deleted",plan.Operation==ConditionalHolonOperation.HardDelete ? 1:0);
            if(command.ExecuteNonQuery()!=1)throw new InvalidDataException("Committed replica head acknowledgement is incomplete.");
        }
    }
    private static string ReplicaSnapshotDigest(string json)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
}

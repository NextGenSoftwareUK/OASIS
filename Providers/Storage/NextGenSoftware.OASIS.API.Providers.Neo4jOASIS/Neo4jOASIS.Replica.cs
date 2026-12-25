using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using ReplicaProviderType=NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public sealed class Neo4jReplicaReconciliationException(Guid operationId,string sourceId,Exception cause)
    :Exception("Reconcile the original Neo4j committed replica receipt before another mutation.",cause),INativeMutationReconciliationRequired
{
    public Guid OperationId {get;}=operationId;
    public string SourceId {get;}=sourceId;
    public string OriginalTransactionId=>string.Empty;
}

public partial class Neo4jOASIS : IBoundCommittedHolonReplicaStorageProvider, ICommittedHolonReplicaInitializationStorageProvider
{
    internal sealed class NeoReplicaStorageBindingException(string code, string message, Exception cause = null)
        : InvalidOperationException(message, cause)
    { internal string Code { get; } = code; }

    public OASISResult<IEnumerable<IHolon>> ApplyBoundCommittedHolonReplica(CommittedHolonReplicaRequest request,
        CosmicStorageIdentity expectedStorage)
        => ApplyBoundCommittedHolonReplicaAsync(request, expectedStorage).GetAwaiter().GetResult();

    public async Task<OASISResult<IEnumerable<IHolon>>> ApplyBoundCommittedHolonReplicaAsync(CommittedHolonReplicaRequest request,
        CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expectedStorage);
        if (request?.SourceConcreteTypes != null)
            return await ApplyReplicaAsync(request, false, expectedStorage, cancellationToken).ConfigureAwait(false);
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsProviderActivated || _driver == null || _storageDriverEndpoint == null)
                return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_STORAGE_BINDING_INVALID",
                    Message = "A bound receiver requires an active driver with its captured native endpoint." };
            return await ApplyReplicaAsync(request, false, expectedStorage, cancellationToken).ConfigureAwait(false);
        }
        finally { _lifecycleGate.Release(); }
    }

    private Task ValidateReplicaStorageBindingAsync(IAsyncTransaction transaction, NeoAtomicHolonWrite write)
        => ValidateNativeStorageBindingAsync(transaction, write.ExpectedStorage, _storageDriverEndpoint,
            write.Cancellation, write.StorageBindingCodePrefix);

    internal static async Task ValidateNativeStorageBindingAsync(IAsyncTransaction transaction,
        CosmicStorageIdentity expected, Uri endpoint, CancellationToken cancellationToken, string codePrefix)
    {
        if (expected == null) return;
        if(endpoint==null)
            throw new NeoReplicaStorageBindingException(codePrefix+"_INVALID","The native driver has no captured endpoint binding.");
        CosmicStorageIdentity actual;
        try
        {
            var rows = await (await transaction.RunAsync("CALL db.info() YIELD id,name RETURN id,name")
                .ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
            actual = ReadStorageIdentity(rows, endpoint);
        }
        catch (Exception cause) when (cause is Neo4jException || cause is InvalidDataException || cause is ArgumentException)
        {
            // A cluster that is unreachable or changing leader cannot be asked; that says nothing about its binding.
            throw new NeoReplicaStorageBindingException(
                codePrefix+(cause is ServiceUnavailableException or SessionExpiredException ? "_UNAVAILABLE":"_INVALID"),
                "Native receiver identity could not be verified in the replica transaction.", cause);
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (actual.BindingFingerprint != expected.BindingFingerprint)
            throw new NeoReplicaStorageBindingException(codePrefix+"_MISMATCH",
                "The native receiver does not match the enrolled storage identity.");
    }

    private sealed class NeoReplicaConflictException(IEnumerable<Guid> ids)
        :InvalidOperationException("Replica source lineage, local revision or enrollment differs for: "+string.Join(",",ids));
    // Exactly {kind, save, delete} with the unit-of-work kind and two GUID part identities; anything
    // else is audited (and refused when unreadable) as a holon receipt.
    private static bool IsUnitOfWorkParentReceipt(string json)
    {
        try
        {
            using var document=System.Text.Json.JsonDocument.Parse(json);
            var root=document.RootElement;
            if(root.ValueKind!=System.Text.Json.JsonValueKind.Object || root.EnumerateObject().Count()!=3)return false;
            return root.TryGetProperty("kind",out var kind) && kind.ValueKind==System.Text.Json.JsonValueKind.String
                && kind.GetString()==ConditionalHolonUnitOfWorkRequest.ReceiptKind
                && root.TryGetProperty("save",out var save) && save.ValueKind==System.Text.Json.JsonValueKind.String && Guid.TryParse(save.GetString(),out _)
                && root.TryGetProperty("delete",out var delete) && delete.ValueKind==System.Text.Json.JsonValueKind.String && Guid.TryParse(delete.GetString(),out _);
        }
        catch(System.Text.Json.JsonException){return false;}
    }
    private sealed class NeoReplicaBaselineAdmissionException(string message,Exception cause=null):IOException(message,cause);

    public OASISResult<IEnumerable<IHolon>> ApplyCommittedHolonReplica(CommittedHolonReplicaRequest request)
        =>ApplyCommittedHolonReplicaAsync(request).GetAwaiter().GetResult();
    public async Task<OASISResult<IEnumerable<IHolon>>> ApplyCommittedHolonReplicaAsync(CommittedHolonReplicaRequest request,
        CancellationToken cancellationToken=default)
        =>await ApplyReplicaAsync(request,false,null,cancellationToken).ConfigureAwait(false);
    public OASISResult<IEnumerable<IHolon>> InitializeCommittedHolonReplica(CommittedHolonReplicaRequest request)
        =>InitializeCommittedHolonReplicaAsync(request).GetAwaiter().GetResult();
    public Task<OASISResult<IEnumerable<IHolon>>> InitializeCommittedHolonReplicaAsync(CommittedHolonReplicaRequest request,
        CancellationToken cancellationToken=default)=>ApplyReplicaAsync(request,true,null,cancellationToken);

    private async Task<OASISResult<IEnumerable<IHolon>>> ApplyReplicaWriteAsync(CommittedHolonReplicaRequest request,bool initialize,
        CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken, Guid? replacesVersionId=null)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            CommittedHolonReplicaPlan.ValidateNativeDestination(request,expectedStorage);
            if (request.SourceConcreteTypes != null)
            {
                var frozen = CommittedHolonReplicaPayload.Read(CommittedHolonReplicaPayload.Capture(request));
                return await RunConcreteWriteOwnerAsync(frozen.OperationId, frozen.Roots, frozen.SaveChildren, frozen.Recursive,
                    frozen.MaxChildDepth, (transaction, endpoint, deadline) => PrepareConcreteReplicaWriteAsync(
                        transaction, endpoint, frozen, initialize, expectedStorage, deadline), cancellationToken).ConfigureAwait(false);
            }
            var plan=initialize ? CommittedHolonReplicaPlan.CreateInitialBaseline(request,ReplicaProviderType.Neo4jOASIS)
                :CommittedHolonReplicaPlan.Create(request,ReplicaProviderType.Neo4jOASIS);
            return await SaveHolonSnapshotsAsync(request.Roots,request.SaveChildren,request.Recursive,request.MaxChildDepth,0,
                new NeoAtomicHolonWrite(plan,request.ActorId,cancellationToken) { ExpectedStorage = expectedStorage, ReplacesVersionId = replacesVersionId, Received = request }).ConfigureAwait(false);
        }
        catch(Exception cause)
        {
            return new OASISResult<IEnumerable<IHolon>>{IsError=true,ErrorCount=1,Exception=cause,
                ErrorCode=cause is OperationCanceledException ? "COSMIC_REPLICA_WRITE_CANCELLED":"COSMIC_REPLICA_WRITE_INVALID",
                Message="Committed replica admission failed."};
        }
    }

    private async Task<List<Holon>> PrepareCommittedReplicaHolonsAsync(IAsyncTransaction transaction,List<Holon> submitted,
        Dictionary<Guid,Holon> observed,NeoAtomicHolonWrite write,CommittedHolonReplicaPlan plan,bool archive)
    {
        var previous=new Dictionary<Guid,Holon>();var conflicts=new List<Guid>();var held=new Dictionary<Guid,IHolon>();
        if(plan.IsInitialBaseline && write.ReplacesVersionId==null)
        {
            if(observed.Values.Any(value=>value!=null))throw new NeoReplicaConflictException(observed.Where(pair=>pair.Value!=null).Select(pair=>pair.Key));
            await VerifyInitialReplicaAbsenceAsync(transaction,submitted.Select(row=>row.Id).ToHashSet(),write.Cancellation).ConfigureAwait(false);
        }
        foreach(var item in submitted.OrderBy(item=>item.Id))
        {
            write.Cancellation.ThrowIfCancellationRequested();
            var row=await(await transaction.RunAsync("MERGE (r:CosmicReplicaHead {HolonId:$id}) ON CREATE SET r.__cosmicClaim=$claim "
                +"SET r.__cosmicLock=true REMOVE r.__cosmicLock RETURN r",
                new{id=item.Id.ToString(),claim=write.Claim}).ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
            var head=row["r"].As<Neo4j.Driver.INode>();var current=observed[item.Id];
            var created=head.Properties.TryGetValue("__cosmicClaim",out var claim) && (string)claim==write.Claim;
            // A change made on a copy is accepted when it was based on exactly the version held here now.
            var basedOnCurrent=!plan.IsInitialBaseline && current!=null && current.VersionId!=Guid.Empty
                && item.PreviousVersionId==current.VersionId && item.Version-1==current.Version;
            if(write.ReplacesVersionId is Guid replaces)
            {
                if(current==null || current.VersionId!=replaces || current.Version>=item.Version
                    || await HasUnfinishedChangeAsync(transaction,item.Id,plan.SourceAuthority).ConfigureAwait(false))
                    conflicts.Add(item.Id);
                previous.Add(item.Id,current);continue;
            }
            if(created)
            {
                if(basedOnCurrent){previous.Add(item.Id,current);continue;}
                if(current!=null || !plan.IsInitialBaseline && (item.Version!=1 || item.PreviousVersionId!=Guid.Empty))conflicts.Add(item.Id);
                previous.Add(item.Id,null);continue;
            }
            if(plan.IsInitialBaseline){conflicts.Add(item.Id);continue;}
            var validated=ReadProtectedReplicaHead(head,item.Id);
            var stored=validated.Snapshot;var revision=validated.Evidence.ProviderRevisionId;
            var sourceId=validated.Evidence.SourceId;var sourceKind=validated.Evidence.SourceAuthority.ToString();
            var hardDeleted=validated.Evidence.HardDeleted;
            previous.Add(item.Id,current ?? stored);
            if(plan.Operation!=ConditionalHolonOperation.HardDelete && !hardDeleted
                && sourceId==plan.SourceId && sourceKind==plan.SourceAuthority.ToString()
                && current!=null && current.VersionId==item.VersionId && current.Version==item.Version
                && stored.VersionId==item.VersionId && stored.Version==item.Version
                && CosmicConcurrency.GetProviderRevisionId(current,ReplicaProviderType.Neo4jOASIS)==revision)
                held.Add(item.Id,stored);
            // The same version under a different revision was rewritten here without a new version: never taken over.
            if(basedOnCurrent && !(current.VersionId==stored.VersionId
                && CosmicConcurrency.GetProviderRevisionId(current,ReplicaProviderType.Neo4jOASIS)!=revision))continue;
            if(sourceId!=plan.SourceId || sourceKind!=plan.SourceAuthority.ToString()
                || item.PreviousVersionId!=stored.VersionId || item.Version-1!=stored.Version
                || (hardDeleted ? current!=null : current==null || current.VersionId!=stored.VersionId
                    || current.Version!=stored.Version || CosmicConcurrency.GetProviderRevisionId(current,ReplicaProviderType.Neo4jOASIS)!=revision))
                conflicts.Add(item.Id);
        }
        // Different content under the held VersionId is not acknowledged; those records are among the conflicts.
        if(submitted.Count!=0 && held.Count==submitted.Count && plan.AcknowledgeHeld(held) is { } acknowledged)
        {
            write.HeldAcknowledgement=acknowledged;
            return submitted;
        }
        if(conflicts.Count!=0)throw new NeoReplicaConflictException(conflicts);
        foreach(var record in submitted)
        {
            var old=previous[record.Id];
            if(archive && old!=null)await ArchiveRecordVersionAsync(transaction,"Holon",old).ConfigureAwait(false);
            record.ProviderUniqueStorageKey??=new Dictionary<ReplicaProviderType,string>();
            record.ProviderUniqueStorageKey[ReplicaProviderType.Neo4jOASIS]=record.Id.ToString();
            record.ProviderMetaData??=new Dictionary<ReplicaProviderType,Dictionary<string,string>>();
            record.ProviderMetaData[ReplicaProviderType.Neo4jOASIS]=old?.ProviderMetaData!=null
                && old.ProviderMetaData.TryGetValue(ReplicaProviderType.Neo4jOASIS,out var local) && local!=null
                ?new Dictionary<string,string>(local):new Dictionary<string,string>();
            CosmicConcurrency.SetProviderRevisionId(record,ReplicaProviderType.Neo4jOASIS,Guid.NewGuid());
            record.InstanceSavedOnProviderType=new NextGenSoftware.Utilities.EnumValue<ReplicaProviderType>(ReplicaProviderType.Neo4jOASIS);
            record.IsNewHolon=false;
            plan.ValidateAcknowledgedRecord(record);
        }
        return submitted;
    }

    private static HolonReplicaHeadRecord ReadProtectedReplicaHead(Neo4j.Driver.INode head,Guid id)
    {
        string Text(string name)=>head.Properties.TryGetValue(name,out var value) && value is string text ? text
            :throw new InvalidDataException("Committed replica head field is missing or invalid: "+name);
        if(!head.Properties.TryGetValue("HardDeleted",out var deleted) || deleted is not bool hardDeleted)
            throw new InvalidDataException("Committed replica deletion state is invalid.");
        return HolonReplicaHeadRecord.Read(id,ReplicaProviderType.Neo4jOASIS,Text("SourceId"),Text("SourceAuthority"),
            Text("SnapshotJson"),Text("SnapshotDigest"),Text("ProviderRevisionId"),hardDeleted);
    }

    private static async Task VerifyInitialReplicaAbsenceAsync(IAsyncTransaction transaction,HashSet<Guid> ids,CancellationToken token)
    {
        // PrepareConditionalHolonsAsync already holds each selected Holon node's
        // native lock (including new placeholders). Related V2 writers cannot pass it.
        var history=await(await transaction.RunAsync("MATCH (v:OasisRecordVersion {Kind:'Holon'}) WHERE v.RecordId IN $ids RETURN count(v) AS count",
            new{ids=ids.Select(id=>id.ToString("D")).ToArray()}).ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
        if(history["count"].As<long>()!=0)throw new NeoReplicaConflictException(ids);

        // The replica's own delivery receipts are left out: every record they name has a replica head, which is kept.
        // Explicit bounded receipt audit; no APOC dependency, metadata inference,
        // unrestricted query fallback, mutation or automatic receipt migration.
        var cursor=await transaction.RunAsync("MATCH (r:CosmicWriteReceipt) WHERE r.ResultJson IS NOT NULL AND coalesce(r.Replica,false)=false RETURN r.ResultJson AS json LIMIT 10001").ConfigureAwait(false);
        var count=0;
        while(await cursor.FetchAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if(++count>10000)throw new NeoReplicaBaselineAdmissionException("Initialization requires an explicit receipt audit beyond 10000 acknowledgements.");
            var json=cursor.Current["json"].As<string>();
            // A unit-of-work parent receipt carries no holons: it only names its save and delete
            // part receipts, which are ordinary conditional receipts audited by this same loop.
            if(IsUnitOfWorkParentReceipt(json))continue;
            IReadOnlyList<IHolon> roots;
            try{roots=ConditionalHolonReceipt.Read(json);}
            catch(Exception cause)when(cause is InvalidDataException or ArgumentException or InvalidCastException)
            {throw new NeoReplicaBaselineAdmissionException("A retained acknowledgement cannot establish target absence.",cause);}
            var graph=HolonGraphWritePlan.Create(roots,true,true,0,0);
            if(graph.Nodes.Any(node=>ids.Contains(node.Snapshot.Id)))throw new NeoReplicaConflictException(ids);
        }
    }

    private static async Task WriteCommittedReplicaHeadsAsync(IAsyncTransaction transaction,CommittedHolonReplicaPlan plan,IEnumerable<IHolon> records)
    {
        var rows=records.Select(record=>{
            var json=OasisJson.Serialize(record);
            return new Dictionary<string,object>{["id"]=record.Id.ToString(),["snapshot"]=json,["digest"]=ReplicaHeadDigest(json),
                ["revision"]=CosmicConcurrency.GetProviderRevisionId(record,ReplicaProviderType.Neo4jOASIS)!.Value.ToString("D")};}).ToList();
        var result=await(await transaction.RunAsync("UNWIND $rows AS row MATCH (r:CosmicReplicaHead {HolonId:row.id}) "
            +"SET r.SourceId=$source,r.SourceAuthority=$authority,r.SnapshotJson=row.snapshot,r.SnapshotDigest=row.digest,r.ProviderRevisionId=row.revision,r.HardDeleted=$deleted "
            +"REMOVE r.__cosmicClaim, r.Forwarded RETURN count(r) AS count",
            new{rows,source=plan.SourceId,authority=plan.SourceAuthority.ToString(),deleted=plan.Operation==ConditionalHolonOperation.HardDelete})
            .ConfigureAwait(false)).SingleAsync().ConfigureAwait(false);
        if(result["count"].As<long>()!=rows.Count)throw new InvalidDataException("Committed replica head acknowledgement is incomplete.");
    }
    // Integrity checksum, not authentication against an authorized native database writer.
    private static string ReplicaHeadDigest(string snapshot)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshot)));
}

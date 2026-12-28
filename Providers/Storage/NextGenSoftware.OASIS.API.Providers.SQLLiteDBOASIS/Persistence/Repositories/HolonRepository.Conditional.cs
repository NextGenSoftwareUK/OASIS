using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    // Microsoft.Data.Sqlite performs native I/O synchronously, including its async APIs.
    // Both public surfaces therefore share one transaction owner; no background replay.
    public Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonWriteAsync(
        ConditionalHolonWriteRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ExecuteAtomicHolonWrite(request,null,cancellationToken));
    }

    public OASISResult<IEnumerable<IHolon>> ExecuteConditionalHolonPropertyWrite(ConditionalHolonPropertyWriteRequest request)
        =>ExecuteAtomicHolonWrite(request?.WriteRequest,null,CancellationToken.None,propertyWrite:request);
    public Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonPropertyWriteAsync(
        ConditionalHolonPropertyWriteRequest request,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ExecuteAtomicHolonWrite(request?.WriteRequest,null,cancellationToken,propertyWrite:request));
    }

    public Task<OASISResult<IEnumerable<IHolon>>> ExecuteBoundConditionalHolonWriteAsync(
        ConditionalHolonWriteRequest request,CosmicStorageIdentity expectedSource,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(ExecuteAtomicHolonWrite(request,null,token,expectedStorage:expectedSource));
    }

    public OASISResult<IEnumerable<IHolon>> ExecuteConditionalHolonWrite(ConditionalHolonWriteRequest request)
        =>ExecuteAtomicHolonWrite(request,null,CancellationToken.None);

    private OASISResult<IEnumerable<IHolon>> ExecuteAtomicHolonWrite(ConditionalHolonWriteRequest request,
        CommittedHolonReplicaRequest replicaRequest,CancellationToken token,HolonReplicationEnrollment enrollment=null,bool initialReplicaBaseline=false, CosmicStorageIdentity expectedStorage=null,ConditionalHolonPropertyWriteRequest propertyWrite=null,SqliteTransaction ambient=null,ConcreteConditionalObservation concreteObservation=null,Guid? replacesVersionId=null)
    {
        // An ambient transaction belongs to a unit-of-work owner: it opens, enlists, commits or rolls back.
        var owned=ambient==null;
        var embedded=request?.Write.ReplicationEnrollment;
        if(enrollment!=null && embedded!=null && (enrollment.SourceId!=embedded.SourceId || !enrollment.TargetIds.SequenceEqual(embedded.TargetIds)
            || enrollment.SourceStorageIdentity?.BindingFingerprint!=embedded.SourceStorageIdentity?.BindingFingerprint
            || enrollment.NativeRoutes.Count!=embedded.NativeRoutes.Count))
            return ConditionalError("COSMIC_REPLICATION_ENROLLMENT_MISMATCH","The explicit and embedded replication enrollments differ.");
        enrollment??=embedded;
        var sourceBinding=enrollment?.SourceStorageIdentity;
        var bindingCodePrefix=replicaRequest==null && (sourceBinding!=null || expectedStorage!=null)
            ? "COSMIC_SOURCE_STORAGE_BINDING":"COSMIC_REPLICA_STORAGE_BINDING";
        expectedStorage??=sourceBinding;
        PreparedGraph graph=null;SqliteTransaction native=null;
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction enlisted=null;
        var commitEntered=false;var opened=false;var rollbackFailed=false;var knownAcknowledgement=false;var admissionComplete=false;
        NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.CommittedHolonReplicaPlan replica=null;
        var operation=ConditionalHolonOperation.Save;var operationId=Guid.Empty;
        OASISResult<IEnumerable<IHolon>> result=null;Exception failure=null;
        void RecordFailure(Exception cause){failure=failure==null ? result?.IsError==true && result.Exception!=null
            ? new AggregateException(result.Exception,cause):cause:new AggregateException(failure,cause);}
        try{result=ApplyInTransaction();}catch(Exception cause){failure=cause;}
        if(owned && native!=null && !commitEntered)
        {
            try{native.Rollback();}catch(Exception cause){rollbackFailed=true;RecordFailure(cause);}
        }
        foreach(var resource in owned ? new IDisposable[]{enlisted,native}:Array.Empty<IDisposable>())
        {try{resource?.Dispose();}catch(Exception cause){RecordFailure(cause);}}
        if(opened){try{_dbContext.Database.CloseConnection();}catch(Exception cause){RecordFailure(cause);}}
        if(failure!=null)
        {
            if(knownAcknowledgement){result.IsWarning=true;result.WarningCount++;result.Exception=failure;
                result.Message="The atomic holon acknowledgement is known, but SQLite cleanup failed.";}
            else
            {
                if(graph!=null)foreach(var entry in _dbContext.ChangeTracker.Entries<HolonModel>().Where(entry=>graph.Models.Any(model=>model.Id==entry.Entity.Id)).ToArray())entry.State=EntityState.Detached;
                var uncertain=commitEntered || rollbackFailed;
                if(result?.IsError==true && !uncertain)result.Exception=failure;
                else result=ConditionalError(uncertain ? "COSMIC_WRITE_RECONCILIATION_REQUIRED"
                    : failure is NextGenSoftware.OASIS.API.Core.Helpers.StorageLifecycleConflictException ? NextGenSoftware.OASIS.API.Core.Helpers.StorageLifecycleConflictException.ErrorCode
                    : failure is HolonDestinationRebindRequiredException ? HolonDestinationRebindRequiredException.Code
                    : failure is SqliteConditionalReceiptInvalidException ? "COSMIC_RECEIPT_INVALID"
                    : failure is SqliteReplicaConflictException ? "COSMIC_REPLICA_LINEAGE_CONFLICT"
                    : failure is SqliteMigrationFenceException fence ? fence.Code
                    : failure is OperationCanceledException ? replicaRequest!=null ? "COSMIC_REPLICA_WRITE_CANCELLED":"COSMIC_CONDITIONAL_WRITE_CANCELLED"
                    : replicaRequest!=null && !admissionComplete && failure is ArgumentException ? "COSMIC_REPLICA_WRITE_INVALID"
                    // Busy, locked, I/O error or cannot open: the replica file was not reached.
                    : replicaRequest!=null && failure is SqliteException {SqliteErrorCode:5 or 6 or 10 or 14} ? "COSMIC_REPLICA_TARGET_UNREACHABLE"
                    : replicaRequest!=null ? "COSMIC_REPLICA_WRITE_FAILED":"COSMIC_CONDITIONAL_WRITE_FAILED",
                    uncertain ? "Reconcile the original durable operation receipt before another mutation.":"The atomic write did not commit.",
                    uncertain ? replicaRequest!=null ? new SqliteReplicaReconciliationException(replicaRequest.OperationId,replicaRequest.SourceId,failure)
                        :new SqliteMutationReconciliationException(graph?.Models.Select(model=>Guid.Parse(model.Id)) ?? Array.Empty<Guid>(),failure):failure);
            }
        }
        if(owned && !commitEntered && !rollbackFailed && !knownAcknowledgement && replicaRequest==null
            && request!=null && expectedStorage!=null && failure is SqliteException aborted
            && aborted.SqliteErrorCode is 5 or 6)
        {
            result=ConditionalError("COSMIC_CONCURRENT_WRITE","The SQLite writer reservation was not committed.",
                new CosmicTransactionAbortedException(operationId,request.Write.ActorId,expectedStorage,failure));
        }
        if(result!=null && operationId!=Guid.Empty){result.MetaData??=new Dictionary<string,string>();result.MetaData["COSMIC.OperationId"]=operationId.ToString("D");}
        return result;

        OASISResult<IEnumerable<IHolon>> ApplyInTransaction()
        {
            token.ThrowIfCancellationRequested();
            if(replicaRequest!=null&&replicaRequest.SourceConcreteTypes==null)replica=initialReplicaBaseline
                ? CommittedHolonReplicaPlan.CreateInitialBaseline(replicaRequest,Core.Enums.ProviderType.SQLLiteDBOASIS,
                    source=>Context.DataContext.ValidateDeletionUtc(source.DeletedDate))
                : CommittedHolonReplicaPlan.Create(replicaRequest,Core.Enums.ProviderType.SQLLiteDBOASIS,
                    source=>Context.DataContext.ValidateDeletionUtc(source.DeletedDate));
            if (request == null && replicaRequest == null) throw new ArgumentNullException(nameof(request));
            if(replicaRequest?.SourceConcreteTypes!=null&&expectedStorage==null)
                return ConditionalError("COSMIC_CONCRETE_REPLICA_BOUND_TARGET_REQUIRED","A tagged replica requires its explicit actual target binding before any native write.");
            if(propertyWrite!=null && !ReferenceEquals(propertyWrite.WriteRequest,request))
                throw new ArgumentException("Selected fields belong to another conditional request.");
            if (request != null && request.Write.Authority != Core.Enums.ProviderType.SQLLiteDBOASIS)
                return ConditionalError("COSMIC_AUTHORITY_MISMATCH", "The conditional request belongs to another provider authority.");
            if (request != null && request.Operation != ConditionalHolonOperation.Save && request.Write.Conditions.Any(condition => !condition.ExpectedRevisionId.HasValue))
                return ConditionalError("COSMIC_DELETE_REQUIRES_REVISION", "Conditional deletion requires an existing revision for every selected record.");
            if (_dbContext.ChangeTracker.HasChanges())
                return ConditionalError("COSMIC_CONTEXT_HAS_PENDING_CHANGES", "A conditional transaction cannot commit unrelated pending context changes.");
            if(concreteObservation!=null&&(replica!=null||!ReferenceEquals(request,concreteObservation.Request)
                ||ambient==null||!ReferenceEquals(ambient,concreteObservation.Owner)))
                throw new InvalidOperationException("A frozen concrete observation belongs only to its exact native part request and owner.");
            graph = replicaRequest?.SourceConcreteTypes!=null
                ?PrepareGraph(replicaRequest.Roots,replicaRequest.SaveChildren,replicaRequest.Recursive,replicaRequest.MaxChildDepth)
                :replica==null ? concreteObservation?.Graph??PrepareGraph(request.Roots, request.SaveChildren, request.Recursive, request.MaxChildDepth)
                : new PreparedGraph(replica.Nodes.Select(node=>CreateHolonModel(node.Snapshot,node.Snapshot.Id)).ToList(),replica.Nodes.ToList(),
                    replica.RootIds.Select(id=>id.ToString()).ToHashSet(),replica.ChildIds);
            operation=replica?.Operation ?? replicaRequest?.Operation ?? request.Operation;
            operationId=replica?.OperationId ?? replicaRequest?.OperationId ?? request.Write.OperationId;
            var conditions = request?.Write.Conditions.ToDictionary(condition => condition.HolonId.ToString());
            if (conditions!=null && !graph.Models.Select(model => model.Id).ToHashSet().SetEquals(conditions.Keys))
                return ConditionalError("COSMIC_CONDITIONS_INCOMPLETE", "Exactly one condition is required for every selected record.");
            string fingerprint=null;
            var ids=graph.Models.Select(model=>model.Id).ToArray();
            foreach (var entry in _dbContext.ChangeTracker.Entries<HolonModel>().ToArray())
                if (ids.Contains(entry.Entity.Id)) entry.State = EntityState.Detached;
            admissionComplete=true;
            if(owned){_dbContext.Database.OpenConnection();
            opened = true;}
            var connection = (SqliteConnection)_dbContext.Database.GetDbConnection();
            // IMMEDIATE acquires the native writer reservation BEFORE reading revisions.
            native = owned ? connection.BeginTransaction(deferred: false) : ambient;
            // Binding admission precedes even exact-receipt replay. The same
            // IMMEDIATE transaction pins the native store until commit/rollback.
            if (expectedStorage != null)
            {
                CosmicStorageIdentity actual;
                try { actual = SqliteStorageIdentity.Read(connection, native); }
                catch (SqliteException cause) when (cause.SqliteErrorCode is 5 or 6 or 10 or 14)
                {
                    // BUSY, LOCKED, IOERR and CANTOPEN are passing native conditions
                    // (for example a volume remount during redeploy), not a bad
                    // identity: report them as retryable so the route is not held.
                    return ConditionalError(bindingCodePrefix+"_UNAVAILABLE",
                        "The receiver identity could not be read (SQLite error "+cause.SqliteErrorCode+"/"+cause.SqliteExtendedErrorCode
                        +"); no replica applied. Retry.", cause);
                }
                catch (Exception cause) when (cause is System.IO.InvalidDataException || cause is SqliteException)
                {
                    // The identity/SQLite messages carry no path or credentials; keep
                    // the cause so a held route shows why it was held.
                    var detail = cause is SqliteException identityError
                        ? "SQLite error "+identityError.SqliteErrorCode+"/"+identityError.SqliteExtendedErrorCode
                        : cause.Message;
                    return ConditionalError(bindingCodePrefix+"_INVALID",
                        "The receiver identity is missing or invalid ("+detail+"); no identity was initialized and no replica applied.", cause);
                }
                if (actual.BindingFingerprint != expectedStorage.BindingFingerprint)
                    return ConditionalError(bindingCodePrefix+"_MISMATCH",
                        "The native receiver does not match the enrolled storage identity.");
            }
            if(owned)enlisted = _dbContext.Database.UseTransaction(native);
            using var ownedConcrete=concreteObservation==null?OpenConcreteReadScope(pointOnly:true,token:token):null;
            var concrete=concreteObservation?.Scope??ownedConcrete;
            CosmicConcreteTypeWriteCapture replicaConcrete=null;
            if(replicaRequest?.SourceConcreteTypes!=null)
            {
                CommittedHolonReplicaPlan.ValidateNativeDestination(replicaRequest,expectedStorage);
                // The source wire binding is logical provenance, not this
                // receiver's identity. Capture the actual already-held target.
                var target=replicaRequest.SourceConcreteTypes.CaptureReceiver(concrete.RequireConcreteCatalog(),
                    graph.Nodes.Select(node=>node.Snapshot));
                if(target.IsError||!target.IsLoaded||target.Result==null)
                    throw new System.IO.InvalidDataException("The tagged source has no admitted actual concrete target.",target.Exception);
                replicaConcrete=target.Result;
                replica=initialReplicaBaseline
                    ?CommittedHolonReplicaPlan.CreateInitialBaseline(replicaRequest,ProviderType.SQLLiteDBOASIS,
                        source=>Context.DataContext.ValidateDeletionUtc(source.DeletedDate),replicaConcrete)
                    :CommittedHolonReplicaPlan.Create(replicaRequest,ProviderType.SQLLiteDBOASIS,
                        source=>Context.DataContext.ValidateDeletionUtc(source.DeletedDate),replicaConcrete);
                var admitted=new PreparedGraph(replica.Nodes.Select(node=>CreateHolonModel(node.Snapshot,node.Snapshot.Id)).ToList(),
                    replica.Nodes.ToList(),replica.RootIds.Select(id=>id.ToString()).ToHashSet(),replica.ChildIds);
                if(!admitted.Models.Select(model=>model.Id).ToHashSet().SetEquals(ids))
                    throw new System.IO.InvalidDataException("Concrete receiver admission changed selected source identities.");
                graph=admitted;
            }
            SqliteHolonMigrationFence.AssertUnfenced(connection, native, ids.Select(Guid.Parse));
            token.ThrowIfCancellationRequested();
            string storedHash=null,storedJson=null;
            if(concreteObservation!=null)
            {storedHash=concreteObservation.ReceiptHash;storedJson=concreteObservation.ReceiptJson;}
            else using(var receipt=connection.CreateCommand())
            {
                receipt.Transaction=native;
                receipt.CommandText="SELECT RequestHash, ResultJson FROM CosmicWriteReceipt WHERE OperationId = $id";
                receipt.Parameters.AddWithValue("$id",operationId.ToString("D"));
                using var reader=receipt.ExecuteReader();
                if(reader.Read()){storedHash=reader.GetString(0);storedJson=reader.GetString(1);}
            }

            Dictionary<string,HolonModel> persisted;
            if(storedJson!=null)
            {
                // A receipt replay never rereads current business rows. Its
                // protected recovery capture survives hard deletion and is
                // admitted only for returning this already committed receipt.
                if(replica==null)
                {
                    var storedReceipt=JObject.Parse(storedJson,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                    if(storedReceipt["fingerprintFormat"]?.Type!=JTokenType.Integer
                        ||storedReceipt.Value<int>("fingerprintFormat") is not (3 or 4 or 5 or 6 or 13 or 14 or 16))
                        return ConditionalError("COSMIC_RECEIPT_FINGERPRINT_RECONCILIATION_REQUIRED","The receipt needs original-intent reconciliation.");
                    if(propertyWrite!=null&&storedReceipt.Value<int>("fingerprintFormat")==5)
                        return ConditionalError("COSMIC_RECEIPT_FINGERPRINT_RECONCILIATION_REQUIRED","The selected receipt binds a historical whole-record domain.");
                    if(storedReceipt["format"]?.Type!=JTokenType.Integer||storedReceipt.Value<int>("format") is not (2 or 3 or 4))
                        return ConditionalError("COSMIC_RECEIPT_ENVELOPE_RECONCILIATION_REQUIRED","The receipt needs integrity-bound acknowledgement reconciliation.");
                    var recovery=ReadConcreteReceiptCapture(storedJson,request);
                    if(recovery!=null&&concreteObservation==null)request=CaptureConcreteConditionalIntent(request,graph,concrete,null,recovery);
                }
                fingerprint=replica?.Fingerprint??ConditionalFingerprint(request,graph,propertyWrite);
                if(enrollment!=null)fingerprint=ReplicationFingerprint(fingerprint,enrollment);
                if(storedHash!=fingerprint)return ConditionalError("COSMIC_OPERATION_ID_REUSED","This operation is bound to different write content or actor.");
                HolonCommittedDelta replayDelta=null;
                var replay=replica==null?ReadConditionalReceipt(storedJson,request,graph,fingerprint,out replayDelta,propertyWrite)
                    :NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ConditionalHolonReceipt.Read(storedJson,replica);
                result=ConditionalSuccess(replay,operation);
                if(replica==null)PublishCommittedDelta(result,replayDelta);
                knownAcknowledgement=true;return result;
            }
            // Same Immediate owner: inspect global locators and full prior
            // native payload before intent hashing, permissions/lifecycle,
            // archives, role preservation and all acknowledged mutations.
            persisted=concreteObservation!=null?concreteObservation.Before.ToDictionary(pair=>pair.Key,pair=>pair.Value)
                :concrete.PointRows.AsNoTracking().Where(row=>ids.Contains(row.Id)).ToArray()
                    .Select(concrete.HydratePoint).ToDictionary(row=>row.Id);
            if(replica==null&&concreteObservation==null)request=CaptureConcreteConditionalIntent(request,graph,concrete,persisted);
            else if(replica!=null)ValidateConcreteReplicaBeforeImages(replicaConcrete,graph.Models,persisted);
            fingerprint=replica?.Fingerprint??ConditionalFingerprint(request,graph,propertyWrite);
            if(enrollment!=null)fingerprint=ReplicationFingerprint(fingerprint,enrollment);
            SqliteDestinationBindings.Approve(connection,native,enrollment,operationId);
            var conflicts = (conditions ?? new Dictionary<string,HolonWriteCondition>()).Select(pair => {
                persisted.TryGetValue(pair.Key, out var actual);
                return (Condition: pair.Value, Actual: actual);
            }).Where(pair => pair.Condition.ExpectedRevisionId.HasValue
                ? pair.Actual == null || pair.Actual.ProviderRevisionId != pair.Condition.ExpectedRevisionId.Value
                : pair.Actual != null).Select(pair => new CosmicConcurrencyConflict {
                    HolonId = pair.Condition.HolonId, ExpectedRevisionId = pair.Condition.ExpectedRevisionId,
                    ActualRevisionId = pair.Actual?.ProviderRevisionId, ActualVersionId = pair.Actual?.VersionId, ActualVersion = pair.Actual?.Version }).ToArray();
            if (conflicts.Length != 0)
                return ConditionalError(CosmicConcurrencyException.Code, "The persisted revisions changed; reload and resolve the conflict.", new CosmicConcurrencyException(conflicts));
            token.ThrowIfCancellationRequested();
            if(propertyWrite!=null)
            {
                for(var index=0;index<graph.Models.Count;index++)
                {
                    var model=graph.Models[index];var id=Guid.Parse(model.Id);
                    if(!propertyWrite.Selections.ContainsKey(id))continue;
                    persisted.TryGetValue(model.Id,out var prior);
                    var authoritative=prior==null ? null:StoredRecordJson.Project<Holon>(GetHolonFromEntity(prior));
                    var merged=ConditionalHolonPlan.ApplyPropertyWriteSelection(propertyWrite,authoritative,graph.Nodes[index].Snapshot);
                    graph.Models[index]=CreateHolonModel(merged,id);
                    if(request.Write.ConcreteTypes?.Routes.TryGetValue(id,out var route)==true)
                        StampCapturedConcreteValues(graph.Nodes[index].Snapshot,graph.Models[index],route,request.Write.ConcreteTypes.Catalog);
                }
            }
            if(replica==null&&operation==ConditionalHolonOperation.Save)ValidateSaveLifecycle(graph.Models,persisted);
            if(replica!=null && PrepareReplicaModels(connection,native,graph,persisted,replica,replicaConcrete,replacesVersionId)
                is { } heldAcknowledgement)
            {
                // Already held: acknowledged, and the uncommitted transaction is rolled back.
                result=ConditionalSuccess(heldAcknowledgement,operation);
                knownAcknowledgement=true;return result;
            }
            var now = DateTime.UtcNow;
            var archiveRevisions=_versionControlEnabled();
            // Detach authoritative prior values before any model, history or native write changes.
            var deltaPrevious=replica==null ? persisted.Values.Select(value=>(IHolon)StoredRecordJson.Project<Holon>(GetHolonFromEntity(value))).ToArray():null;
            for (var index = 0; index < graph.Models.Count; index++)
            {
                var model = graph.Models[index];
                persisted.TryGetValue(model.Id, out var previous);
                if(previous!=null && archiveRevisions)ArchiveHolonRevision(connection,native,previous);
                if(replica==null)
                {
                    if (request.Operation != ConditionalHolonOperation.Save)
                    {
                        var deleting = GetHolonFromEntity(previous);
                        deleting.DeletedDate = now; deleting.DeletedByAvatarId = request.Write.ActorId;
                        NextGenSoftware.OASIS.API.Core.Holons.OChain.OChainStamper.StampDeletion(deleting);
                        model = CreateHolonModel(deleting, Guid.Parse(previous.Id));
                    }
                    model.Version = previous == null ? 1 : checked(previous.Version + 1);
                    model.PreviousVersionId = previous?.VersionId ?? Guid.Empty;
                    model.VersionId = Guid.NewGuid();
                    // Physical deletion has no AddOrUpdate write; retain its acknowledgement token in the receipt.
                    if (operation == ConditionalHolonOperation.HardDelete) model.ProviderRevisionId = Guid.NewGuid();
                    model.ModifiedDate = previous == null ? DateTime.MinValue : now;
                    model.ModifiedByAvatarId = previous == null ? Guid.Empty.ToString() : request.Write.ActorId.ToString();
                    if (previous == null) { model.CreatedDate = now; model.CreatedByAvatarId = request.Write.ActorId.ToString(); }
                    if (request.Operation != ConditionalHolonOperation.Save)
                    {
                        model.IsActive = false; model.DeletedDate = now;
                        model.DeletedByAvatarId = request.Write.ActorId.ToString();
                    }
                }
                if(replica==null && operation==ConditionalHolonOperation.Save)
                {
                    var extension=OasisJson.ParseStoredObject(model.PersistentValueJson);
                    var field=nameof(Holon.ChildRoleManifestJson);
                    if(request.SubmittedRelationships.TryGetValue(Guid.Parse(model.Id),out var manifest))
                        extension[field]=HolonChildRoleManifestJson.Serialize(manifest);
                    else
                    {
                        var stored=previous==null ? null:OasisJson.ParseStoredObject(previous.PersistentValueJson).Property(field);
                        if(stored==null)extension.Remove(field);else extension[field]=stored.Value.DeepClone();
                    }
                    model.PersistentValueJson=extension.ToString(Formatting.None);
                }
                if (operation == ConditionalHolonOperation.HardDelete)
                {
                    if(previous!=null){concrete.DeleteCapturedPayload(previous);_dbContext.Holons.Remove(previous);}
                    graph.Models[index] = model;
                }
                else graph.Models[index] = AddOrUpdateHolon(model,replica!=null,null,previous!=null&&HasConcreteRoute(previous)?previous:null);
            }
            _dbContext.SaveChanges();
            if(operation!=ConditionalHolonOperation.HardDelete)
                foreach(var model in graph.Models)concrete.MoveCapturedWrittenPayload(model);
            concrete.ValidateWrittenPayloads(graph.Models);
            // Materialize and encode the exact acknowledgement before COMMIT. Replay never re-reads a newer record.
            var acknowledged = CommittedGraph(graph);
            var acknowledgement=ConditionalSuccess(acknowledged,operation);
            var delta=replica==null ? HolonCommittedDelta.Capture(operationId,request.Write.ActorId,ProviderType.SQLLiteDBOASIS,
                operation,now,deltaPrevious,graph.Models.Select(GetHolonFromEntity),archiveRevisions):null;
            var receiptJson = replica==null ? WriteConditionalReceipt(acknowledged,request,fingerprint,delta,propertyWrite)
                : NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ConditionalHolonReceipt.Write(acknowledged,replica);
            if(replica==null){_ = ReadConditionalReceipt(receiptJson,request,graph,fingerprint,out _,propertyWrite);PublishCommittedDelta(acknowledgement,delta);}
            if(replica!=null){_ = NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ConditionalHolonReceipt.Read(receiptJson,replica);
                WriteReplicaHeads(connection,native,acknowledged,replica);}
            if(enrollment!=null)WriteReplicationObligations(connection,native,request,enrollment,acknowledged,now);
            using (var receipt = connection.CreateCommand())
            {
                receipt.Transaction = native;
                receipt.CommandText = "INSERT INTO CosmicWriteReceipt(OperationId, RequestHash, ResultJson, CommittedAtUtc) VALUES ($id, $hash, $json, $at)";
                receipt.Parameters.AddWithValue("$id", operationId.ToString("D"));
                receipt.Parameters.AddWithValue("$hash", fingerprint);
                receipt.Parameters.AddWithValue("$json", receiptJson);
                receipt.Parameters.AddWithValue("$at", now.ToString("O"));
                receipt.ExecuteNonQuery();
            }
            token.ThrowIfCancellationRequested();
            if(!owned){result=acknowledgement;return result;}
            commitEntered = true;
            enlisted.Commit();
            result=acknowledgement;knownAcknowledgement=true;return result;
        }
    }

    private static OASISResult<IEnumerable<IHolon>> ConditionalError(string code, string message, Exception exception = null)
        => new() { IsError = true, ErrorCount = 1, IsSaved = false, ErrorCode = code, Message = message, Exception = exception };
    private static OASISResult<IEnumerable<IHolon>> ConditionalSuccess(IEnumerable<IHolon> records, ConditionalHolonOperation operation)
    {
        var roots=records.ToList();var selected=NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.HolonGraphWritePlan.Create(roots,true,true,0,0);
        foreach(var node in selected.Nodes)node.Source.IsNewHolon=false;
        return new(roots) { IsSaved = operation == ConditionalHolonOperation.Save,
            IsDeleted = operation != ConditionalHolonOperation.Save,
            SavedCount=operation == ConditionalHolonOperation.Save ? selected.Nodes.Count:0,
            DeletedCount = operation == ConditionalHolonOperation.Save ? 0 : selected.Nodes.Count, HasAnyHolonsChanged = true };
    }

    private static void PublishCommittedDelta(OASISResult<IEnumerable<IHolon>> result,HolonCommittedDelta delta)
    {
        result.MetaData??=new Dictionary<string,string>();
        if(delta==null)result.MetaData["COSMIC.CommittedDeltaUnavailable"]="ReceiptPredatesDelta";
        else result.MetaData[HolonCommittedDelta.ResultMetadataKey]=delta.SummaryJson;
    }

    private static int ConditionalFingerprintFormat(ConditionalHolonWriteRequest request,ConditionalHolonPropertyWriteRequest propertyWrite=null)
        => (request.Write.ConcreteTypes==null?0:10)+(propertyWrite!=null ? 6 : request.SubmittedRelationships.Count == 0 ? 3 : 4);

    private static string ConditionalFingerprint(ConditionalHolonWriteRequest request, PreparedGraph graph,ConditionalHolonPropertyWriteRequest propertyWrite=null)
    {
        var nodes = new JArray();
        foreach (var node in graph.Nodes)
        {
            var values = (JObject)StoredRecordJson.CaptureRuntimeToken(node.Snapshot);
            values.Remove(nameof(Holon.ChildRoleManifestJson));
            // These values are assigned by persistence, rather than part of the logical write intent.
            foreach (var field in new[] { "Version", "VersionId", "PreviousVersionId", "CreatedDate", "ModifiedDate",
                "CreatedByAvatarId", "ModifiedByAvatarId", "CreatedProviderType", "InstanceSavedOnProviderType" }) values.Remove(field);
            // Only this authority assigns its current key/revision. Foreign observations remain persisted write intent.
            if (values["ProviderUniqueStorageKey"] is JObject keys)
            {
                keys.Remove(ProviderType.SQLLiteDBOASIS.ToString());
                if (!keys.Properties().Any()) values.Remove("ProviderUniqueStorageKey");
            }
            if (values["ProviderMetaData"] is JObject providerFields)
            {
                if (providerFields[ProviderType.SQLLiteDBOASIS.ToString()] is JObject local)
                {
                    local.Remove(CosmicConcurrency.ProviderRevisionMetadataKey);
                    if (!local.Properties().Any()) providerFields.Remove(ProviderType.SQLLiteDBOASIS.ToString());
                }
                if (!providerFields.Properties().Any()) values.Remove("ProviderMetaData");
            }
            values["Id"] = node.Snapshot.Id; values["ParentHolonId"] = node.Snapshot.ParentHolonId;
            if(propertyWrite?.Selections.TryGetValue(node.Snapshot.Id,out var selectedPaths)==true)
                values=ConditionalHolonPlan.SelectedFingerprintRecord(node.Snapshot,values,selectedPaths);
            nodes.Add(values);
        }
        var content = new JObject { ["fingerprintFormat"] = ConditionalFingerprintFormat(request,propertyWrite), ["actor"] = request.Write.ActorId, ["operation"] = request.Operation.ToString(),
            ["children"] = request.SaveChildren, ["recursive"] = request.Recursive, ["depth"] = request.MaxChildDepth,
            ["roots"] = new JArray(request.Roots.Select(root => root.Id)), ["nodes"] = nodes,
            ["authority"] = request.Write.Authority.ToString(),
            ["conditions"] = JArray.FromObject(request.Write.Conditions.OrderBy(condition => condition.HolonId)) };
        if(request.SubmittedRelationships.Count>0)
        {
            content["intentFormat"]=2;
            content["relationships"]=new JArray(request.SubmittedRelationships.OrderBy(pair=>pair.Key)
                .Select(pair=>JObject.Parse(HolonChildRoleManifestJson.Serialize(pair.Value))));
        }
        if(propertyWrite!=null)content["propertyWrites"]=JObject.Parse(propertyWrite.CanonicalSelectionJson);
        if(request.Write.ConcreteTypes!=null)content["concreteCapture"]=request.Write.ConcreteTypes.Fingerprint;
        return NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ConditionalHolonPlan.ComputeFingerprint(content);
    }

}

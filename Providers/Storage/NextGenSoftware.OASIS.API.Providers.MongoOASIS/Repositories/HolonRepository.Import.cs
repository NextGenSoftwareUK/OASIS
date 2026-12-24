using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal Task<OASISResult<bool>> ImportAtomicAsync(IEnumerable<Holon> holons,Action<Holon,Holon> preserveAudit,Action<IReadOnlyList<Holon>> prepareResponse=null,
        Action<IReadOnlyDictionary<Guid,BsonDocument>,IReadOnlyDictionary<Guid,BsonDocument>> prepareBodies=null,
        MongoAtomicHolonWrite conditional=null,Action<Holon,Holon> prepareMembership=null,
        Action<IReadOnlyDictionary<Guid,BsonDocument>> finalizeResponse=null,IClientSessionHandle ambient=null,
        ConcreteWriteObservation concreteObservation=null,
        ConcreteReadOwner replicaConcreteOwner=null,CosmicConcreteTypeWriteCapture replicaConcreteCapture=null,
        Action markReplicaReceiptReplay=null)
    {
        // Mongo's documented client behaviour: a TransientTransactionError (write conflict, code 112) aborted
        // before any commit attempt committed nothing, so the whole transaction is re-run from a fresh snapshot.
        // Only a transaction this method owns is retried; an ambient one belongs to its caller.
        var list=holons as IList<Holon> ?? holons?.ToList();
        return MongoTransactionRetry.RunAsync(ambient==null,state=>ImportAtomicOnceAsync(list,preserveAudit,prepareResponse,prepareBodies,
            conditional,prepareMembership,finalizeResponse,ambient,concreteObservation,replicaConcreteOwner,replicaConcreteCapture,
            markReplicaReceiptReplay,state),conditional?.CancellationToken ?? CancellationToken.None);
    }

    private async Task<OASISResult<bool>> ImportAtomicOnceAsync(IEnumerable<Holon> holons,Action<Holon,Holon> preserveAudit,Action<IReadOnlyList<Holon>> prepareResponse,
        Action<IReadOnlyDictionary<Guid,BsonDocument>,IReadOnlyDictionary<Guid,BsonDocument>> prepareBodies,
        MongoAtomicHolonWrite conditional,Action<Holon,Holon> prepareMembership,
        Action<IReadOnlyDictionary<Guid,BsonDocument>> finalizeResponse,IClientSessionHandle ambient,
        ConcreteWriteObservation concreteObservation,
        ConcreteReadOwner replicaConcreteOwner,CosmicConcreteTypeWriteCapture replicaConcreteCapture,
        Action markReplicaReceiptReplay,MongoTransactionRetry.State retry)
    {
        // An ambient session belongs to a unit-of-work owner that starts, commits or aborts it.
        var owned=ambient==null;
        var result=new OASISResult<bool>();
        if(conditional!=null) result.MetaData = new Dictionary<string,string>
            { ["COSMIC.OperationId"] = conditional.Plan.OperationId.ToString("D") };
        var validatingPayload=false;
        try
        {
            var cancellation = conditional?.CancellationToken ?? CancellationToken.None;
            var replica = conditional?.Plan as CommittedHolonReplicaPlan;
            var edit = conditional?.Plan as ConditionalHolonPlan;
            if ((replicaConcreteOwner == null) != (replicaConcreteCapture == null)
                || replicaConcreteOwner != null && (replica == null || ambient == null || concreteObservation != null
                    || !replicaConcreteOwner.Storage.OwnsTransaction(ambient)
                    || !ReferenceEquals(replicaConcreteOwner.Catalog, replicaConcreteCapture.Catalog)))
                throw new InvalidOperationException("Concrete replica execution requires its borrowed target transaction and catalogue.");
            cancellation.ThrowIfCancellationRequested();
            var entries=holons.ToList();
            if(entries.Any(row=>row==null || row.HolonId==Guid.Empty) || entries.GroupBy(row=>row.HolonId).Any(group=>group.Count()>1))
                throw new ArgumentException("Import requires distinct nonempty holon identities.");
            // One immutable native owner for every namespace in this transaction.
            // Public context setters cannot redirect heads/fences/outbox mid-await.
            var database = _dbContext.MongoDB;
            var typed=database.GetCollection<Holon>(MongoDbContext.HolonCollectionName);
            var raw=database.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName,typed.Settings);
            using var ownedSession=owned ? await database.Client.StartSessionAsync(cancellationToken:cancellation).ConfigureAwait(false):null;
            var session=ambient ?? ownedSession;
            if(owned)session.StartTransaction(new TransactionOptions(readConcern:ReadConcern.Snapshot,writeConcern:WriteConcern.WMajority.With(journal:true)));
            var commitAttempted=false;var mutationsStarted=false;
            string sessionId=null;long transactionNumber=0;
            try
            {
                await ValidateReplicaStorageBindingAsync(database, session, conditional?.ExpectedStorage, cancellation,
                    conditional?.Plan is ConditionalHolonPlan ? "COSMIC_SOURCE_STORAGE_BINDING":"COSMIC_REPLICA_STORAGE_BINDING").ConfigureAwait(false);
                if(concreteObservation!=null)
                {
                    concreteObservation.Require(session,conditional?.Plan);
                    await ValidateReplicaStorageBindingAsync(database,session,concreteObservation.Source.Catalog.StorageIdentity,cancellation,
                        "COSMIC_CONCRETE_STORAGE_BINDING").ConfigureAwait(false);
                }
                var concreteClock=System.Diagnostics.Stopwatch.StartNew();
                AggregateOptions ConcreteOptions()
                {
                    cancellation.ThrowIfCancellationRequested();var remaining=TimeSpan.FromSeconds(30)-concreteClock.Elapsed;
                    if(remaining<=TimeSpan.Zero)throw new MongoCqlGraphTimeoutException();
                    return new AggregateOptions{Collation=Collation.Simple,MaxTime=TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)),BatchSize=16,AllowDiskUse=false};
                }
                var ordinaryConcreteOwner=conditional==null?await CaptureConcreteReadOwnerAsync(session,ConcreteOptions,cancellation).ConfigureAwait(false):null;
                if(ordinaryConcreteOwner!=null)await ValidateReplicaStorageBindingAsync(database,session,
                    ordinaryConcreteOwner.Catalog.StorageIdentity,cancellation,"COSMIC_CONCRETE_STORAGE_BINDING").ConfigureAwait(false);
                var ordinaryConcreteRoutes=new Dictionary<Guid,CosmicConcreteTypeRoute>();
                var physicalConcreteCapture=concreteObservation?.Capture??replicaConcreteCapture;
                var physicalConcreteOwner=concreteObservation?.Source??replicaConcreteOwner??ordinaryConcreteOwner;
                var receipts = database.GetCollection<BsonDocument>("CosmicWriteReceipt");
                if (conditional != null)
                {
                    await MongoHolonMigrationFence.AssertUnfencedAsync(database, session, entries.Select(row => row.HolonId), cancellation).ConfigureAwait(false);
                    // An observed write already read this exact receipt in this exact transaction (Require above proves
                    // the same session and operation) and nothing has written it since: read it once, not twice.
                    var receipt = concreteObservation != null ? concreteObservation.Receipt
                        : await receipts.Find(session, new BsonDocument("_id", conditional.Plan.OperationId.ToString("D")))
                            .SingleOrDefaultAsync(cancellation).ConfigureAwait(false);
                    if (receipt != null)
                    {
                        if (receipt.GetValue("Fingerprint", BsonNull.Value) != conditional.Plan.Fingerprint)
                            throw new MongoConditionalIntentException();
                        try { conditional.ReplayReceipt(receipt["ResultJson"].AsString); }
                        catch (Exception invalid) { throw new MongoConditionalReceiptException("Stored conditional acknowledgement is invalid.", invalid); }
                        // The validated receipt proves the original durable outcome. Closing this
                        // admission transaction cannot revoke it, or trigger a second abort attempt.
                        // Record-gate touches are aborted, never committed by receipt replay.
                        if (replica != null) markReplicaReceiptReplay?.Invoke();
                        result.Result=true; result.IsSaved=true; result.SavedCount=entries.Count;
                        try { if(owned)await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false); }
                        catch(Exception cleanup)
                        {
                            result.IsWarning=true; result.WarningCount++; result.Exception=cleanup;
                            result.Message="Mongo committed acknowledgement replay succeeded, but read-only transaction cleanup failed.";
                        }
                        return result;
                    }
                    // Positive receipt replay commits neither graph nor admission touches. For an absent receipt, a
                    // committed fence write makes a stale snapshot conflict before mutation.
                    await TouchOperationFenceAsync(database,session, conditional.Plan.OperationId, cancellation).ConfigureAwait(false);
                }
                // Snapshot absence is not a predicate lock. Every graph mutation
                // touches the same persistent per-holon fence, including hard deletes.
                // A baseline must establish absence before any other mutation won it.
                await FenceReplicaInitializationAsync(session, entries.Select(row=>row.HolonId), replica?.IsInitialBaseline==true, cancellation).ConfigureAwait(false);
                var staged=new List<(BsonDocument Body,bool New)>();
                var bodies=new Dictionary<Guid,BsonDocument>();
                var observations=new Dictionary<Guid,BsonDocument>();
                var observedEntities=new Dictionary<Guid,Holon>();
                var conflicts = new List<CosmicConcurrencyConflict>();
                // Read every record being written in ONE command (same transaction and snapshot, nothing is written until
                // after the loop) instead of one round trip per record.
                ILookup<Guid,BsonDocument> stored=null;
                if(concreteObservation==null)
                {
                    var serializer=typed.DocumentSerializer;
                    var wanted=Builders<Holon>.Filter.In(row=>row.HolonId,entries.Select(row=>row.HolonId))
                        .Render(new RenderArgs<Holon>(serializer,typed.Settings.SerializerRegistry));
                    List<BsonDocument> found;
                    if(physicalConcreteOwner!=null)
                    {
                        using var cursor=await raw.AggregateAsync<BsonDocument>(session,physicalConcreteOwner.Pipeline(new[]{
                            new BsonDocument("$match",wanted)}),ConcreteOptions(),cancellation).ConfigureAwait(false);
                        found=await cursor.ToListAsync(cancellation).ConfigureAwait(false);
                    }
                    else found=await raw.Find(session,wanted).ToListAsync(cancellation).ConfigureAwait(false);
                    stored=found.ToLookup(body=>BsonSerializer.Deserialize<Holon>(body).HolonId);
                }
                foreach(var holon in entries)
                {
                    BsonDocument observed;
                    if(concreteObservation!=null)
                    {
                        concreteObservation.Before.TryGetValue(holon.HolonId,out var capturedBefore);
                        observed=capturedBefore?.DeepClone().AsBsonDocument;
                    }
                    else
                    {
                        var matches=stored[holon.HolonId].Take(2).ToList();
                        if(matches.Count>1)throw new StorageIdentityAmbiguousException();
                        observed=matches.SingleOrDefault();
                    }
                    var existing=observed==null ? null:BsonSerializer.Deserialize<Holon>(observed);
                    if(ordinaryConcreteOwner!=null)CaptureOrdinaryConcreteRoute(holon,existing,ordinaryConcreteOwner,ordinaryConcreteRoutes);
                    var proposedRoute=CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon{Id=holon.HolonId,MetaData=holon.MetaData});
                    var storedRoute=existing==null?null:CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon{Id=existing.HolonId,MetaData=existing.MetaData});
                    if(proposedRoute.IsError||storedRoute?.IsError==true)throw new System.IO.InvalidDataException("A native concrete route marker is malformed.");
                    if (replicaConcreteCapture != null)
                    {
                        replicaConcreteCapture.Routes.TryGetValue(holon.HolonId, out var targetRoute);
                        if ((targetRoute == null) != (proposedRoute.Result == null)
                            || targetRoute != null && !targetRoute.SameRoute(proposedRoute.Result)
                            || existing != null && ((targetRoute == null) != (storedRoute.Result == null)
                                || targetRoute != null && !targetRoute.SameRoute(storedRoute.Result)))
                            throw new InvalidDataException("The proposed and stored replica routes must agree with the actual target capture.");
                    }
                    if((proposedRoute.Result!=null||storedRoute?.Result!=null)&&physicalConcreteCapture?.Routes.ContainsKey(holon.HolonId)!=true
                        &&!ordinaryConcreteRoutes.ContainsKey(holon.HolonId))
                        throw new System.IO.InvalidDataException("A routed native write requires its pre-fingerprint same-owner observation.");
                    if(observed!=null){observations.Add(holon.HolonId,observed);observedEntities.Add(holon.HolonId,existing);}
                    if(edit!=null)
                    {
                        var expected=edit.ExpectedRevisions[holon.HolonId];
                        if(expected.HasValue ? existing==null || existing.ProviderRevisionId!=expected.Value : existing!=null)
                            conflicts.Add(new CosmicConcurrencyConflict { HolonId=holon.HolonId, ExpectedRevisionId=expected,
                                ActualRevisionId=existing?.ProviderRevisionId, ActualVersionId=existing?.VersionId, ActualVersion=existing?.Version });
                    }
                }
                if(ordinaryConcreteRoutes.Count!=0)physicalConcreteCapture=new CosmicConcreteTypeWriteCapture(ordinaryConcreteOwner.Catalog,ordinaryConcreteRoutes);
                if(conflicts.Count!=0) throw new CosmicConcurrencyException(conflicts);
                if(edit?.PropertyWrite!=null)
                {
                    var selected=edit.PropertyWrite.Selections;
                    var frozen=edit.Nodes.ToDictionary(node=>node.Snapshot.Id,node=>node.Snapshot);
                    for(var index=0;index<entries.Count;index++)
                    {
                        var entry=entries[index];
                        if(!selected.ContainsKey(entry.HolonId))continue;
                        observedEntities.TryGetValue(entry.HolonId,out var previous);
                        var authoritative=previous==null ? null:Core.Serialization.StoredRecordJson.Project<Core.Holons.Holon>(
                            Helpers.DataHelper.ConvertMongoEntityToOASISHolon(previous,false));
                        var merged=edit.ApplySelectedValues(authoritative,frozen[entry.HolonId]);
                        entries[index]=Helpers.DataHelper.ConvertOASISHolonToMongoEntity(merged,false);
                    }
                }
                if(replica==null&&(edit==null||edit.Operation==ConditionalHolonOperation.Save))
                    foreach(var proposal in entries)
                        if(observedEntities.TryGetValue(proposal.HolonId,out var previous))
                            HolonSaveLifecycle.RequireCompatibleSave(previous.DeletedDate,previous.DeletedByAvatarId,proposal.IsActive,proposal.DeletedDate,proposal.DeletedByAvatarId);
                if(replica!=null)
                    await PrepareCommittedReplicaEntitiesAsync(database,session, entries, observations, replica, cancellation).ConfigureAwait(false);
                var now=DateTime.UtcNow;
                for(var index=0;index<entries.Count;index++)
                {
                    var holon=entries[index];
                    observedEntities.TryGetValue(holon.HolonId,out var existing);
                    if(edit!=null && edit.Operation!=ConditionalHolonOperation.Save)
                        entries[index]=holon=existing;
                    prepareMembership?.Invoke(holon,existing);
                    if(replica==null) preserveAudit(holon,existing);
                    if(replica==null && existing!=null)
                    {
                        holon.CreatedProviderType=existing.CreatedProviderType;
                        holon.CreatedOASISType=existing.CreatedOASISType;
                    }
                    if(replica==null && existing==null && holon.CreatedProviderType==null)
                        holon.CreatedProviderType=new NextGenSoftware.Utilities.EnumValue<Core.Enums.ProviderType>(Core.Enums.ProviderType.MongoDBOASIS);
                    if(edit!=null)
                    {
                        holon.PreviousVersionId=existing?.VersionId ?? Guid.Empty;
                        holon.VersionId=Guid.NewGuid(); holon.Version=checked((existing?.Version ?? 0)+1);
                        holon.ModifiedDate=existing==null ? DateTime.MinValue : now;
                        holon.ModifiedByAvatarId=existing==null ? Guid.Empty.ToString() : conditional.ActorId.ToString();
                        if(existing==null) {holon.CreatedDate=now;holon.CreatedByAvatarId=conditional.ActorId.ToString();}
                        if(conditional.Plan.Operation!=ConditionalHolonOperation.Save)
                        {holon.DeletedDate=now;holon.DeletedByAvatarId=conditional.ActorId.ToString();holon.IsActive=false;}
                    }
                    PrepareNativeHolonIdentity(holon);
                    MongoNativeRecordWriter.RotateHolonRevision(holon);
                }
                // Finish every provider-owned identity/revision before graph response materialization.
                prepareResponse?.Invoke(entries);
                foreach(var holon in entries)
                {
                    validatingPayload=true;
                    var body=MongoNativeRecordWriter.SerializePayload(typed,holon);
                    validatingPayload=false;
                    if(observations.TryGetValue(holon.HolonId,out var observed))
                        MongoNativeRecordWriter.RetainUnknownFields<Holon>(body,observed);
                    staged.Add((body,observed==null));
                    bodies.Add(holon.HolonId,body);
                }
                // Native frontier preparation remains inside the snapshot, before the first write.
                prepareBodies?.Invoke(bodies,observations);
                foreach (var holon in entries)
                {
                    var body = bodies[holon.HolonId];
                    observations.TryGetValue(holon.HolonId, out var original);
                    if (replica == null && conditional?.Plan.Operation != ConditionalHolonOperation.HardDelete)
                        MongoHolonSeal.Apply(body, original, MongoHolonSeal.Owner(holon.CreatedByAvatarId));
                    if (original != null)
                        MongoNativeHolonHistory.Stage(body, original, holon.MetaData);
                }
                // Validate the actual BSON representation before any native mutation or receipt.
                if(replica!=null)
                    foreach(var body in bodies.Values)
                        replica.ValidateAcknowledgedRecord(Helpers.DataHelper.ConvertMongoEntityToOASISHolon(BsonSerializer.Deserialize<Holon>(body),false));
                finalizeResponse?.Invoke(bodies);
                var receiptJson=conditional?.CaptureReceipt(observations,bodies,now);
                string replicationPayload=null;
                if(edit?.ReplicationEnrollment!=null)
                {
                    replicationPayload=conditional.CaptureReplicationPayload?.Invoke()
                        ?? throw new System.IO.InvalidDataException("An enrolled write requires its frozen committed payload before mutation.");
                    var delivery=CommittedHolonReplicaPayload.Read(replicationPayload);
                    if(delivery.OperationId!=edit.OperationId || delivery.ActorId!=conditional.ActorId
                        || delivery.SourceAuthority!=edit.Authority || delivery.SourceId!=edit.ReplicationEnrollment.SourceId)
                        throw new System.IO.InvalidDataException("The replication payload differs from its enrolled source operation.");
                    CommittedHolonReplicaSourceValidation.Validate(delivery,bodies.Values.Select(body=>
                        Helpers.DataHelper.ConvertMongoEntityToOASISHolon(BsonSerializer.Deserialize<Holon>(body),false)));
                }
                cancellation.ThrowIfCancellationRequested();
                if(staged.Count>1&&conditional?.Plan.Operation!=ConditionalHolonOperation.HardDelete
                    &&!staged.Any(entry=>physicalConcreteCapture?.Routes.ContainsKey(Guid.Parse(entry.Body["HolonId"].AsString))==true))
                {
                    // No record of this write has a concrete payload to move: every insert and replacement goes out in ONE
                    // ordered bulk command (same operations, same order, same acknowledgement checks as one by one).
                    mutationsStarted=true;
                    var written=await raw.BulkWriteAsync(session,staged.Select(entry=>entry.New
                        ?(WriteModel<BsonDocument>)new InsertOneModel<BsonDocument>(entry.Body)
                        :new ReplaceOneModel<BsonDocument>(new BsonDocument("_id",entry.Body["_id"]),entry.Body)),
                        new BulkWriteOptions{IsOrdered=true},cancellation).ConfigureAwait(false);
                    if(!written.IsAcknowledged||written.InsertedCount!=staged.Count(entry=>entry.New))
                        throw new InvalidOperationException("Imported insertion was not acknowledged.");
                    if(written.MatchedCount!=staged.Count(entry=>!entry.New))
                        throw new InvalidOperationException("Imported replacement was not acknowledged.");
                    staged.Clear();
                }
                foreach(var entry in staged)
                {
                    mutationsStarted=true;
                    if(physicalConcreteCapture!=null)retry.ExternalEffects=true; // payload moves outside the transaction: never replay
                    if(conditional?.Plan.Operation==ConditionalHolonOperation.HardDelete)
                    {
                        var deleted=await raw.DeleteOneAsync(session,new BsonDocument("_id",entry.Body["_id"]),cancellationToken:cancellation).ConfigureAwait(false);
                        if(!deleted.IsAcknowledged || deleted.DeletedCount!=1) throw new InvalidOperationException("Conditional deletion was not acknowledged.");
                    }
                    else if(entry.New) await raw.InsertOneAsync(session,entry.Body,cancellationToken:cancellation).ConfigureAwait(false);
                    else
                    {
                        var replaced=await raw.ReplaceOneAsync(session,new BsonDocument("_id",entry.Body["_id"]),entry.Body,cancellationToken:cancellation).ConfigureAwait(false);
                        if(!replaced.IsAcknowledged || replaced.MatchedCount!=1) throw new InvalidOperationException("Imported replacement was not acknowledged.");
                    }
                    var logical=Guid.Parse(entry.Body["HolonId"].AsString);
                    if(physicalConcreteCapture?.Routes.ContainsKey(logical)==true)
                    {
                        if(conditional?.Plan.Operation==ConditionalHolonOperation.HardDelete)
                            await physicalConcreteOwner.Storage.DeletePayloadAsync(physicalConcreteCapture,logical,entry.Body["_id"]).ConfigureAwait(false);
                        else
                            await physicalConcreteOwner.Storage.MoveWrittenPayloadAsync(physicalConcreteCapture,logical,entry.Body).ConfigureAwait(false);
                    }
                }
                if(replica!=null)
                    await WriteCommittedReplicaHeadsAsync(database,session,bodies,replica,cancellation).ConfigureAwait(false);
                if(replicationPayload!=null)
                    await WritePrimaryHolonObligationsAsync(database,session,edit,conditional.ActorId,replicationPayload,now,cancellation).ConfigureAwait(false);
                if(conditional!=null)
                {
                    var committedReceipt=new BsonDocument{{"_id",conditional.Plan.OperationId.ToString("D")},
                        {"Fingerprint",conditional.Plan.Fingerprint},{"ResultJson",receiptJson},{"CommittedAtUtc",now},
                        {"HolonIds",new BsonArray(entries.Select(row=>row.HolonId.ToString("D")))}};
                    AddConcreteReceiptCapture(committedReceipt,concreteObservation);
                    await receipts.InsertOneAsync(session,committedReceipt,cancellationToken:cancellation).ConfigureAwait(false);
                }
                if(!owned){result.Result=true;result.IsSaved=true;result.SavedCount=entries.Count;return result;}
                // Capture identity before dispatch; cleanup must not erase the original commit evidence.
                sessionId=session.ServerSession.Id.ToJson();
                transactionNumber=session.WrappedCoreSession.CurrentTransaction.TransactionNumber;
                commitAttempted=true;
                await session.CommitTransactionAsync(cancellation).ConfigureAwait(false);
                result.Result=true;result.IsSaved=true;result.SavedCount=entries.Count;
            }
            catch(Exception cause)
            {
                retry.TransientConflict=!commitAttempted && MongoTransactionFailure.IsWriteConflict(cause);
                result.IsError=true;
                result.Exception=commitAttempted ? new MongoTransactionReconciliationException(sessionId,transactionNumber,cause):cause;
                result.Message="Mongo holon save transaction failed.";
                if(cause is CosmicConcurrencyException) result.ErrorCode=CosmicConcurrencyException.Code;
                else if(cause is StorageLifecycleConflictException) result.ErrorCode=StorageLifecycleConflictException.ErrorCode;
                else if(cause is HolonDestinationRebindRequiredException) result.ErrorCode=HolonDestinationRebindRequiredException.Code;
                else if(cause is MongoConditionalIntentException) result.ErrorCode="COSMIC_OPERATION_ID_REUSED";
                else if(cause is MongoReplicaStorageBindingException binding) result.ErrorCode=binding.Code;
                else if(cause is MongoReplicaConflictException) result.ErrorCode="COSMIC_REPLICA_LINEAGE_CONFLICT";
                else if(cause is MongoReplicaBaselineAdmissionException) result.ErrorCode="COSMIC_REPLICA_BASELINE_RECONCILIATION_REQUIRED";
                else if(cause is MongoReplicaHeadException) result.ErrorCode="COSMIC_REPLICA_HEAD_INVALID";
                else if(cause is MongoConditionalReceiptException) result.ErrorCode="COSMIC_RECEIPT_INVALID";
                else if(cause is StorageIdentityAmbiguousException) result.ErrorCode=OASISResultErrorCodes.AmbiguousIdentity;
                else if(!commitAttempted && (MongoTransactionFailure.IsWriteConflict(cause)
                    || conditional!=null && cause is MongoWriteException write && write.WriteError?.Category==ServerErrorCategory.DuplicateKey
                    || conditional!=null && cause is MongoBulkWriteException bulkWrite
                        && bulkWrite.WriteErrors.Any(error=>error.Category==ServerErrorCategory.DuplicateKey)))
                    result.ErrorCode=conditional==null ? StorageLifecycleConflictException.ErrorCode : "COSMIC_CONCURRENT_WRITE";
                else if(!mutationsStarted && (cause is ArgumentException || validatingPayload && cause is BsonSerializationException))
                    result.ErrorCode="HYPERDRIVE_PAYLOAD_INVALID";
                if(conditional!=null && result.ErrorCode==null)
                    result.ErrorCode=commitAttempted ? "COSMIC_WRITE_RECONCILIATION_REQUIRED"
                        : cause is OperationCanceledException ? replica==null ? "COSMIC_CONDITIONAL_WRITE_CANCELLED" : "COSMIC_REPLICA_WRITE_CANCELLED"
                        : replica==null ? "COSMIC_CONDITIONAL_WRITE_FAILED" : "COSMIC_REPLICA_WRITE_FAILED";
                result.Message=MongoTransactionRetry.SaveFailureMessage(result.ErrorCode,cause,commitAttempted);
                try {if(owned && !commitAttempted && session.IsInTransaction) await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false);}
                catch(Exception abort)
                {
                    result.Exception=conditional==null ? new AggregateException(result.Exception,abort)
                        :new CosmicTransactionReconciliationRequiredException(conditional.Plan.OperationId,
                            new AggregateException(result.Exception,abort));
                    if(conditional!=null)result.ErrorCode="COSMIC_WRITE_RECONCILIATION_REQUIRED";
                }
                if(owned && !commitAttempted && result.ErrorCode=="COSMIC_CONCURRENT_WRITE"
                    && conditional?.ExpectedStorage!=null && conditional.Plan is ConditionalHolonPlan primary
                    && result.Exception is not AggregateException
                    && !NativeMutationReconciliation.IsRequired(result.Exception))
                    result.Exception=new CosmicTransactionAbortedException(primary.OperationId,primary.ActorId,
                        conditional.ExpectedStorage,result.Exception);
                if(result.Exception is AggregateException || NativeMutationReconciliation.IsRequired(result.Exception)) retry.TransientConflict=false; // abort failed: outcome needs reconciliation
            }
        }
        catch(Exception cause)
        {
            if(result.IsSaved && !result.IsError)
            {
                result.IsWarning=true;result.WarningCount++;result.Exception=result.Exception==null ? cause:new AggregateException(result.Exception,cause);
                result.Message="Mongo committed acknowledgement succeeded, but session cleanup failed.";
            }
            else
            {
                result.IsError=true;
                result.Exception=result.Exception==null ? cause:new AggregateException(result.Exception,cause);
                result.Message="Mongo holon save could not be prepared (the save was not applied).";
                if(result.ErrorCode==null && cause is ArgumentException) result.ErrorCode="HYPERDRIVE_PAYLOAD_INVALID";
                if(conditional!=null && result.ErrorCode==null) result.ErrorCode="COSMIC_CONDITIONAL_WRITE_FAILED";
            }
        }
        return result;
    }
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    public sealed class ResumableMigrationRow:Holon
    {public int Score {get;set;} public string Caption {get;set;}="";public decimal Amount {get;set;}}
    private static CosmicModel ResumableMigrationModel(bool after)
    {
        var builder=new CosmicModelBuilder();var entity=builder.Entity<ResumableMigrationRow>();
        entity.Property(row=>row.Score).HasMetadataKey(after?"job.points":"job.score");
        entity.Property(row=>row.Caption).IsRequired().HasMetadataKey(after?"job.title":"job.caption");
        entity.Property(row=>row.Amount).HasMetadataKey(after?"job.balance":"job.amount");
        var model=builder.Build();Assert.IsFalse(model.IsError,model.Message+model.Exception);return model.Result;
    }
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeResumableLogicalMigrationsCommitProgressAcrossBoundedBatches(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyResumableMigrationJourney,
            nativeJourneySuffix:"-resumable-migrations-native.json");
    private static async Task<NativeFixtureJourneyProof> VerifyResumableMigrationJourney(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var actor=Guid.NewGuid();var foreignActor=Guid.NewGuid();
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var foreign=CosmicQueryReadAccess.OwnerOrPublic(foreignActor).Result;var authority=adapter.QueryProviderType;
        var beforeModel=ResumableMigrationModel(false);var afterModel=ResumableMigrationModel(true);
        var before=beforeModel.CaptureMigrationSnapshot<ResumableMigrationRow>("resumable-native","v1");
        var after=afterModel.CaptureMigrationSnapshot<ResumableMigrationRow>("resumable-native","v2");
        Assert.IsFalse(before.IsError,before.Message+before.Exception);Assert.IsFalse(after.IsError,after.Message+after.Exception);
        var plan=new CosmicModelMigrationPlan(before.Result,after.Result);var name="migration-job-"+Guid.NewGuid().ToString("N");
        var rows=Enumerable.Range(0,33).Select(i=>new ResumableMigrationRow{Id=Guid.NewGuid(),Name=name,Score=i,
            Caption="record-"+i,Amount=MigrationPreciseRetired+i,IsActive=true,IsPublic=true}).ToArray();
        foreach(var row in rows){owned.Add(row.Id);row.MetaData["unmapped-job-value"]="preserved";}
        CosmicModelMigrationJobProfile<ResumableMigrationRow> Profile(CosmicModelMigrationDirection direction,CosmicQueryReadAccess policy)
        {
            var model=direction==CosmicModelMigrationDirection.Up?beforeModel:afterModel;
            var query=CosmicQuery<ResumableMigrationRow>.Create(CosmicQueryScope.Named(authority).Result)
                .WithReadAccess(policy).Result.WithModel(model).Result.Where(row=>row.Name==name);
            Assert.IsFalse(query.IsError,query.Message+query.Exception);
            return new CosmicModelMigrationJobProfile<ResumableMigrationRow>("reviewed-resumable",plan,direction,query.Result,
                allowUnversionedSource:direction==CosmicModelMigrationDirection.Up,
                allowUnversionedTarget:direction==CosmicModelMigrationDirection.Down);
        }
        var upProfile=Profile(CosmicModelMigrationDirection.Up,access);var downProfile=Profile(CosmicModelMigrationDirection.Down,access);
        var foreignProfile=Profile(CosmicModelMigrationDirection.Down,foreign);
        var upId=Guid.NewGuid();var downId=Guid.NewGuid();var foreignId=Guid.NewGuid();
        owned.AddRange(new[]{upId,downId,foreignId});
        var upOps=Enumerable.Range(0,3).Select(_=>Guid.NewGuid()).ToArray();
        var downOps=Enumerable.Range(0,3).Select(_=>Guid.NewGuid()).ToArray();var staleOp=Guid.NewGuid();var foreignOp=Guid.NewGuid();
        // All deterministic identities are registered before any potentially ambiguous acknowledgement.
        foreach(var op in upOps.Concat(new[]{staleOp}))owned.Add(CosmicModelMigrationJobs.GetHistoryRecordId(upId,op));
        foreach(var op in downOps)owned.Add(CosmicModelMigrationJobs.GetHistoryRecordId(downId,op));
        owned.Add(CosmicModelMigrationJobs.GetHistoryRecordId(foreignId,foreignOp));
        async Task Timed(string key,Func<Task> action)
        {var timer=System.Diagnostics.Stopwatch.StartNew();try{await action();}finally{timings.Add(key,timer.ElapsedMilliseconds);}}
        void Saved<T>(OASISResult<T> result){Assert.IsFalse(result.IsError,result.Message+result.Exception);Assert.IsTrue(result.IsSaved);}
        void Refused<T>(OASISResult<T> result){Assert.IsTrue(result.IsError);Assert.IsFalse(result.IsSaved);Assert.IsFalse(result.HasAnyHolonsChanged);}
        string storageBinding="";
        void Progress(CosmicModelMigrationJob job,int records,int steps,CosmicModelMigrationJobStatus status)
        {Assert.AreEqual(storageBinding,job.StorageBinding);Assert.AreEqual((long)records,job.MigratedRecords);Assert.AreEqual((long)steps,job.CommittedSteps);Assert.AreEqual(status,job.Status);}
        var initial=new Dictionary<Guid,Guid>();var finalUp=new Dictionary<Guid,Guid>();var finalDown=new Dictionary<Guid,Guid>();
        CosmicModelMigrationJob upJob=null!;CosmicModelMigrationJob downJob=null!;Guid originalUpRevision=Guid.Empty;
        OASISResult<CosmicModelMigrationJobBatchReceipt> first=null!;
        await Timed("job-seed-33-two-commits",async()=>
        {
            foreach(var batch in rows.Chunk(32))using(var seed=CosmicSession.Create(manager,adapter,access,beforeModel).Result)
            {foreach(var row in batch)Assert.IsFalse(seed.Add(row).IsError);Saved(await seed.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));}
            foreach(var row in rows)initial.Add(row.Id,CosmicConcurrency.GetProviderRevisionId(row,authority)!.Value);
            // Explicit isolated fixture setup through the existing configured provider contract.
            // SQLite may initialize its durable identity singleton here; job reads never do so.
            var identity=await ((ICosmicStorageIdentityProvider)provider).CaptureStorageIdentityAsync();
            Assert.IsFalse(identity.IsError,identity.Message+identity.Exception);Assert.IsNotNull(identity.Result);
            storageBinding=identity.Result.BindingFingerprint;
        });
        await Timed("job-start-up",async()=>
        {
            var startOperation = Guid.NewGuid();
            var started = await CosmicModelMigrationJobs.StartAsync(manager, adapter, upProfile, upId, startOperation);
            Saved(started);
            upJob = started.Result;
            originalUpRevision = upJob.Revision;
            Progress(upJob, 0, 0, CosmicModelMigrationJobStatus.Running);
            var createdState = await CosmicModelMigrationJobs.ReadBatchStateAsync(manager, adapter, upProfile, upId, startOperation);
            Assert.IsFalse(createdState.IsError, createdState.Message);
            Assert.IsTrue(createdState.IsLoaded);
            Assert.AreEqual(originalUpRevision, createdState.Result.Job.Revision);
            Assert.IsNull(createdState.Result.History);
        });
        await Timed("job-up-first-and-atomic-history",async()=>
        {
            first=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,upProfile,upId,upJob.Revision,upOps[0]);Saved(first);
            Assert.AreEqual(32,first.Result.Revisions.Count);upJob=first.Result.Job;Progress(upJob,32,1,CosmicModelMigrationJobStatus.Running);
            foreach(var pair in first.Result.Revisions){Assert.IsTrue(initial.ContainsKey(pair.Key));Assert.AreNotEqual(initial[pair.Key],pair.Value);finalUp.Add(pair.Key,pair.Value);}
            var history=await CosmicModelMigrationJobs.GetBatchHistoryAsync(manager,adapter,upProfile,upId,upOps[0]);
            Assert.IsFalse(history.IsError,history.Message+history.Exception);Assert.AreEqual(originalUpRevision,history.Result.PreviousJobRevision);
            Assert.AreEqual(32,history.Result.ExpectedSourceRevisions.Count);Assert.AreEqual(32L,history.Result.MigratedRecordsAfter);
            foreach(var pair in history.Result.ExpectedSourceRevisions)Assert.AreEqual(initial[pair.Key],pair.Value);
            var persisted=await CosmicModelMigrationJobs.GetAsync(manager,adapter,upProfile,upId);Assert.IsFalse(persisted.IsError);
            Assert.AreEqual(upJob.Revision,persisted.Result.Revision);Assert.AreEqual(first.Result.HistoryRecordId,persisted.Result.LastHistoryId);
        });
        await Timed("job-stale-race-refuses-no-history",async()=>
        {
            var stale=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,upProfile,upId,originalUpRevision,staleOp);Refused(stale);
            Assert.AreEqual("COSMIC_MIGRATION_JOB_REVISION_CONFLICT",stale.ErrorCode);
            var unconfirmed = await CosmicModelMigrationJobs.ReadBatchStateAsync(manager, adapter, upProfile, upId, staleOp);
            Assert.IsFalse(unconfirmed.IsError, unconfirmed.Message);
            Assert.IsTrue(unconfirmed.IsLoaded);
            Assert.AreEqual(upJob.Revision, unconfirmed.Result.Job.Revision);
            Assert.IsNull(unconfirmed.Result.History);
            var history=await CosmicModelMigrationJobs.GetBatchHistoryAsync(manager,adapter,upProfile,upId,staleOp);
            Assert.IsFalse(history.IsError);Assert.IsNull(history.Result);
            var current=await CosmicModelMigrationJobs.GetAsync(manager,adapter,upProfile,upId);Assert.IsFalse(current.IsError);Assert.AreEqual(upJob.Revision,current.Result.Revision);
        });
        await Timed("job-repeated-operation-no-replay",async()=>
        {
            var replay=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,upProfile,upId,upJob.Revision,upOps[0]);Refused(replay);
            Assert.AreEqual("COSMIC_MIGRATION_JOB_OPERATION_EXISTS",replay.ErrorCode);
            var history=await CosmicModelMigrationJobs.GetBatchHistoryAsync(manager,adapter,upProfile,upId,upOps[0]);Assert.IsFalse(history.IsError);
            Assert.AreEqual(first.Result.HistoryRecordId,history.Result.Id);Assert.AreEqual(1L,history.Result.CommittedStepsAfter);
        });
        await Timed("job-up-resume-second",async()=>
        {
            var resumed=await CosmicModelMigrationJobs.GetAsync(manager,adapter,Profile(CosmicModelMigrationDirection.Up,access),upId);Assert.IsFalse(resumed.IsError);
            var batch=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,upProfile,upId,resumed.Result.Revision,upOps[1]);Saved(batch);
            Assert.AreEqual(1,batch.Result.Revisions.Count);foreach(var pair in batch.Result.Revisions){Assert.IsFalse(finalUp.ContainsKey(pair.Key));finalUp.Add(pair.Key,pair.Value);}
            upJob=batch.Result.Job;Progress(upJob,33,2,CosmicModelMigrationJobStatus.Running);
        });
        await Timed("job-up-drained-at-snapshot",async()=>
        {
            var drained=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,upProfile,upId,upJob.Revision,upOps[2]);Saved(drained);
            Assert.AreEqual(0,drained.Result.Revisions.Count);upJob=drained.Result.Job;Progress(upJob,33,3,CosmicModelMigrationJobStatus.DrainedAtSnapshot);
            var latest = await CosmicModelMigrationJobs.ReadBatchStateAsync(manager, adapter, upProfile, upId, upOps[2]);
            Assert.IsFalse(latest.IsError, latest.Message);
            Assert.AreEqual(upJob.Revision, latest.Result.Job.Revision);
            Assert.AreEqual<Guid?>(latest.Result.Job.LastHistoryId, latest.Result.History.Id);
            Assert.AreEqual(latest.Result.Job.CommittedSteps, latest.Result.History.CommittedStepsAfter);
            var earlier = await CosmicModelMigrationJobs.ReadBatchStateAsync(manager, adapter, upProfile, upId, upOps[0]);
            Assert.IsFalse(earlier.IsError, earlier.Message);
            Assert.AreEqual(upJob.Revision, earlier.Result.Job.Revision);
            Assert.AreEqual(upOps[0], earlier.Result.History.OperationId);
            Assert.AreEqual(originalUpRevision, earlier.Result.History.PreviousJobRevision);
            Assert.IsTrue(earlier.Result.History.CommittedStepsAfter < earlier.Result.Job.CommittedSteps);
            var history=await CosmicModelMigrationJobs.GetBatchHistoryAsync(manager,adapter,upProfile,upId,upOps[2]);Assert.IsFalse(history.IsError);
            Assert.AreEqual(0,history.Result.ExpectedSourceRevisions.Count);Assert.AreEqual(CosmicModelMigrationJobStatus.DrainedAtSnapshot,history.Result.StatusAfter);
        });
        async Task CheckRows(CosmicModel model,IReadOnlyDictionary<Guid,Guid> revisions,bool afterMigration)
        {
            using var read=CosmicSession.Create(manager,adapter,access,model).Result;
            var found=await read.Linq<ResumableMigrationRow>().Result.Where(row=>row.Name==name).OrderBy(row=>row.Score).ToCosmicListAsync();
            Assert.IsFalse(found.IsError,found.Message+found.Exception);Assert.AreEqual(33,found.Result.Count);Assert.AreEqual(33,revisions.Count);
            for(var i=0;i<33;i++)
            {
                var row=found.Result[i];Assert.AreEqual(i,row.Score);Assert.AreEqual("record-"+i,row.Caption);Assert.AreEqual(MigrationPreciseRetired+i,row.Amount);
                Assert.AreEqual("preserved",row.MetaData["unmapped-job-value"].ToString());Assert.AreEqual(revisions[row.Id],CosmicConcurrency.GetProviderRevisionId(row,authority));
                Assert.AreEqual(actor,row.CreatedByAvatarId);Assert.IsTrue(row.IsPublic);
                Assert.IsFalse(row.MetaData.ContainsKey(afterMigration?"job.score":"job.points"));
            }
        }
        await Timed("job-up-all-data-and-revisions",()=>CheckRows(afterModel,finalUp,true));
        await Timed("job-foreign-public-does-not-grant-write",async()=>
        {
            var privateJob=await CosmicModelMigrationJobs.GetAsync(manager,adapter,foreignProfile,upId);Assert.IsTrue(privateJob.IsError||privateJob.Result==null);
            var foreignState = await CosmicModelMigrationJobs.ReadBatchStateAsync(manager, adapter, foreignProfile, upId, upOps[0]);
            Assert.IsTrue(foreignState.IsError || !foreignState.IsLoaded);
            Assert.IsNull(foreignState.Result);
            var privateHistory=await CosmicModelMigrationJobs.GetBatchHistoryAsync(manager,adapter,foreignProfile,upId,upOps[0]);Assert.IsTrue(privateHistory.IsError||privateHistory.Result==null);
            var started=await CosmicModelMigrationJobs.StartAsync(manager,adapter,foreignProfile,foreignId,Guid.NewGuid());Saved(started);
            var denied=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,foreignProfile,foreignId,started.Result.Revision,foreignOp);Refused(denied);
            var missing=await CosmicModelMigrationJobs.GetBatchHistoryAsync(manager,adapter,foreignProfile,foreignId,foreignOp);Assert.IsFalse(missing.IsError);Assert.IsNull(missing.Result);
            var job=await CosmicModelMigrationJobs.GetAsync(manager,adapter,foreignProfile,foreignId);Assert.IsFalse(job.IsError);Assert.AreEqual(started.Result.Revision,job.Result.Revision);
        });
        await Timed("job-down-start-first",async()=>
        {
            var started=await CosmicModelMigrationJobs.StartAsync(manager,adapter,downProfile,downId,Guid.NewGuid());Saved(started);
            var batch=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,downProfile,downId,started.Result.Revision,downOps[0]);Saved(batch);
            Assert.AreEqual(32,batch.Result.Revisions.Count);foreach(var pair in batch.Result.Revisions){Assert.AreNotEqual(finalUp[pair.Key],pair.Value);finalDown.Add(pair.Key,pair.Value);}
            downJob=batch.Result.Job;Progress(downJob,32,1,CosmicModelMigrationJobStatus.Running);
        });
        await Timed("job-down-resume-second-drain",async()=>
        {
            var resumed=await CosmicModelMigrationJobs.GetAsync(manager,adapter,Profile(CosmicModelMigrationDirection.Down,access),downId);Assert.IsFalse(resumed.IsError);
            var second=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,downProfile,downId,resumed.Result.Revision,downOps[1]);Saved(second);
            Assert.AreEqual(1,second.Result.Revisions.Count);foreach(var pair in second.Result.Revisions){Assert.IsFalse(finalDown.ContainsKey(pair.Key));finalDown.Add(pair.Key,pair.Value);}
            var drained=await CosmicModelMigrationJobs.ExecuteNextBatchAsync(manager,adapter,downProfile,downId,second.Result.Job.Revision,downOps[2]);Saved(drained);
            Assert.AreEqual(0,drained.Result.Revisions.Count);downJob=drained.Result.Job;Progress(downJob,33,3,CosmicModelMigrationJobStatus.DrainedAtSnapshot);
            foreach(var op in downOps){var history=await CosmicModelMigrationJobs.GetBatchHistoryAsync(manager,adapter,downProfile,downId,op);Assert.IsFalse(history.IsError);Assert.IsNotNull(history.Result);}
        });
        await Timed("job-down-all-data-and-source-revisions",()=>CheckRows(beforeModel,finalDown,false));
        Assert.AreEqual(44,owned.Count);Assert.AreEqual(12,timings.Count);
        Assert.AreEqual(0,rows[0].Score);Assert.AreEqual(MigrationPreciseRetired,rows[0].Amount);
        return new NativeFixtureJourneyProof(12,11,new Dictionary<string,bool>{
            ["thirtyThreeRecordsAcrossTwoBatches"]=true,["persistedJobResumeUpAndDown"]=true,
            ["atomicJobSourceHistoryCommit"]=true,["sourceOnlyRevisionReceipts"]=true,
            ["staleJobRevisionRefusesWithoutHistory"]=true,["operationIdentityNeverReplays"]=true,
            ["exactDecimalAndUnmappedValuesPreserved"]=true,["publicReadDoesNotGrantMigration"]=true,
            ["privateActorOwnedProgressAndHistory"]=true,["emptyDrainIsSnapshotObservationOnly"]=true,
            ["actualNativeTypedReloads"]=true,["cleanupIdentitiesRegisteredBeforeDispatch"]=true,
            ["heldBatchStateReconciliation"]=true});
    }
}

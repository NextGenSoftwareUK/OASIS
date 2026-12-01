using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativePessimisticWriteLocksHoldExcludeAndReleaseWithPermissionChecks(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyPessimisticWriteLocks,
            nativeJourneySuffix:"-pessimistic-write-lock-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyPessimisticWriteLocks(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var scope=CosmicQueryScope.Named(authority).Result;
        async Task<TValue> Timed<TValue>(string name,Func<Task<TValue>> action)
        {var watch=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,watch.ElapsedMilliseconds);}}
        var root=new Holon{Id=Guid.NewGuid(),Name="write-lock-root",IsActive=true,IsPublic=true};owned.Add(root.Id);
        await using(var seed=CosmicSession.Create(manager,adapter,access).Result)
        {
            Assert.IsFalse(seed.Add(root).IsError);
            var saved=await Timed("lock-seed",()=>seed.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        CosmicQuery<Holon> Query(CosmicQueryReadAccess policy)=>CosmicQuery<Holon>.Create(scope).WithReadAccess(policy).Result.Where(row=>row.Id==root.Id).Result.Take(2).Result;
        async Task<Holon> Outside()
        {
            var read=await CosmicLinq.Create(manager,adapter,Query(access),2).Result.ToCosmicSingleAsync();
            Assert.IsFalse(read.IsError,read.Message+read.Exception);return read.Result;
        }
        Guid Revision(IHolon row)
        {var revision=CosmicConcurrency.GetProviderRevisionId(row,authority);Assert.IsTrue(revision.HasValue);Assert.AreNotEqual(Guid.Empty,revision.Value);return revision.Value;}
        void SamePersistent(IHolon expected,IHolon actual)
        {
            Assert.IsTrue(StoredRecordValueEquality.Equivalent(HolonChangeTracking.Values(expected),HolonChangeTracking.Values(actual)),
                "A lock-only operation must leave persistent values, provider revision and metadata unchanged.");
            Assert.AreEqual(Revision(expected),Revision(actual));
        }
        void Receipt(OASISResult<CosmicPessimisticWriteLock> locked,Guid revision)
        {
            Assert.IsFalse(locked.IsError,locked.Message+locked.Exception);Assert.IsFalse(locked.IsSaved);Assert.IsFalse(locked.HasAnyHolonsChanged);
            Assert.AreEqual(root.Id,locked.Result.HolonId);Assert.AreEqual(revision,locked.Result.ExpectedRevision);Assert.AreEqual(authority,locked.Result.Authority);
            Assert.AreEqual(authority==ProviderType.SQLLiteDBOASIS?CosmicPessimisticWriteLockScope.Database:CosmicPessimisticWriteLockScope.Record,locked.Result.Scope);
        }
        // A separate real held SDK owner attempts an ordinary conditional write,
        // not another lock API or a simulated mutex. Its native transaction has
        // a one-second deadline; no retry or background work survives this await.
        async Task<OASISResult<bool>> Writer(Holon original,string name,bool contention)
        {
            var opened=await CosmicNativeTransaction.BeginAsync(manager,adapter,access,
                new CosmicNativeTransactionOptions(maximumOperations:16,maximumRows:16,durationMilliseconds:contention?1000:30000));
            if(opened.IsError)
            {
                Assert.IsTrue(contention&&authority==ProviderType.SQLLiteDBOASIS,
                    "Only SQLite's existing BEGIN IMMEDIATE may fail before a contending SDK owner opens: "+opened.Message+opened.Exception);
                return new(){IsError=true,ErrorCount=1,ErrorCode=opened.ErrorCode,Message=opened.Message,Exception=opened.Exception};
            }
            await using var transaction=opened.Result;
            var candidate=(Holon)HolonChangeTracking.Clone(original);candidate.Name=name;candidate.IsNewHolon=false;candidate.Version++;candidate.VersionId=Guid.NewGuid();
            var request=new ConditionalHolonUnitOfWorkRequest(
                new ConditionalHolonWrite(Guid.NewGuid(),actor,authority,new[]{new HolonWriteCondition(candidate.Id,Revision(original))}),
                new[]{new ConditionalHolonUnitOfWorkEntry(candidate,ConditionalHolonOperation.Save)});
            var staged=await transaction.StageAsync(request);
            if(staged.IsError)
            {
                Assert.IsTrue(contention,staged.Message+staged.Exception);Assert.AreEqual(CosmicNativeTransactionState.Faulted,transaction.State);
                var aborted=await transaction.RollbackAsync();Assert.IsFalse(aborted.IsError,aborted.Message+aborted.Exception);
                return new(){IsError=true,ErrorCount=1,ErrorCode=staged.ErrorCode,Message=staged.Message,Exception=staged.Exception};
            }
            Assert.IsFalse(contention,"A real concurrent writer acquired a record already locked by another held owner.");
            Assert.IsFalse(staged.IsSaved);
            var committed=await transaction.CommitAsync();Assert.IsFalse(committed.IsError,committed.Message+committed.Exception);Assert.IsTrue(committed.IsSaved);
            return new(true){IsSaved=true,HasAnyHolonsChanged=true};
        }

        var original=await Timed("lock-original",Outside);var revision=Revision(original);
        var began=await Timed("lock-owner-begin",()=>CosmicNativeTransaction.BeginAsync(manager,adapter,access,new CosmicNativeTransactionOptions(maximumRows:64)));
        Assert.IsFalse(began.IsError,began.Message+began.Exception);
        await using(var transaction=began.Result)
        {
            Receipt(await Timed("lock-owner-acquire",()=>transaction.AcquireWriteLockAsync(root.Id,revision)),revision);
            Assert.AreEqual(CosmicNativeTransactionState.Active,transaction.State);Assert.AreEqual(0,transaction.OperationIds.Count);
            var rejected=await Timed("lock-writer-excluded",()=>Task.Run(()=>Writer(original,"must-not-persist",true)));
            Assert.IsTrue(rejected.IsError);Assert.IsFalse(rejected.IsSaved);
            SamePersistent(original,await Timed("lock-outside-unchanged",Outside));
            var rollback=await Timed("lock-owner-rollback",()=>transaction.RollbackAsync());Assert.IsFalse(rollback.IsError,rollback.Message+rollback.Exception);
        }
        Assert.IsTrue((await Timed("lock-write-after-rollback",()=>Writer(original,"after-rollback",false))).IsSaved);
        var afterRollback=await Timed("lock-after-rollback",Outside);Assert.AreEqual("after-rollback",afterRollback.Name);
        Assert.AreNotEqual(revision,Revision(afterRollback));

        // Exercise the actual stateful session surface without staging a write.
        await using(var session=CosmicSession.Create(manager,adapter,access).Result)
        {
            Assert.IsFalse(session.Attach(afterRollback).IsError);
            Assert.IsFalse((await Timed("lock-session-begin",()=>session.BeginTransactionAsync())).IsError);
            Receipt(await Timed("lock-session-acquire",()=>session.AcquireWriteLockAsync(root.Id,Revision(afterRollback))),Revision(afterRollback));
            Assert.AreEqual(CosmicEntityState.Unchanged,session.State(afterRollback).Result);
            var committed=await Timed("lock-only-commit",()=>session.CommitTransactionAsync());
            Assert.IsFalse(committed.IsError,committed.Message+committed.Exception);Assert.IsFalse(committed.IsSaved);Assert.IsFalse(committed.HasAnyHolonsChanged);
        }
        var afterCommit=await Timed("lock-only-commit-unchanged",Outside);SamePersistent(afterRollback,afterCommit);
        Assert.IsTrue((await Timed("lock-write-after-commit",()=>Writer(afterCommit,"after-commit",false))).IsSaved);
        var final=await Timed("lock-final-write",Outside);Assert.AreEqual("after-commit",final.Name);

        var foreign=CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result;
        var foreignOpen=await Timed("lock-foreign-begin",()=>CosmicNativeTransaction.BeginAsync(manager,adapter,foreign));Assert.IsFalse(foreignOpen.IsError,foreignOpen.Message+foreignOpen.Exception);
        await using(var transaction=foreignOpen.Result)
        {
            var readable=await Timed("lock-foreign-public-read",()=>transaction.ReadAsync(Query(foreign),2));
            Assert.IsFalse(readable.IsError,readable.Message+readable.Exception);Assert.AreEqual(1,readable.Result.Count);
            var denied=await Timed("lock-foreign-denied",()=>transaction.AcquireWriteLockAsync(root.Id,Revision(final)));
            Assert.IsTrue(denied.IsError);Assert.AreEqual("COSMIC_WRITE_LOCK_FORBIDDEN",denied.ErrorCode);Assert.AreEqual(CosmicNativeTransactionState.Faulted,transaction.State);
            Assert.IsTrue((await transaction.CommitAsync()).IsError);Assert.IsFalse((await Timed("lock-foreign-rollback",()=>transaction.RollbackAsync())).IsError);
        }
        var staleOpen=await Timed("lock-stale-begin",()=>CosmicNativeTransaction.BeginAsync(manager,adapter,access));Assert.IsFalse(staleOpen.IsError,staleOpen.Message+staleOpen.Exception);
        await using(var transaction=staleOpen.Result)
        {
            var stale=await Timed("lock-stale-revision",()=>transaction.AcquireWriteLockAsync(root.Id,revision));
            Assert.IsTrue(stale.IsError);Assert.AreEqual("COSMIC_WRITE_CONFLICT",stale.ErrorCode);Assert.AreEqual(CosmicNativeTransactionState.Faulted,transaction.State);
            Assert.IsTrue((await transaction.CommitAsync()).IsError);Assert.IsFalse((await Timed("lock-stale-rollback",()=>transaction.RollbackAsync())).IsError);
        }
        // The stateless surface also delegates to the same native owner.
        await using(var session=CosmicStatelessSession.Create(manager,adapter,access).Result)
        {
            var absent=await session.AcquireWriteLockAsync(root.Id,Revision(final));Assert.IsTrue(absent.IsError);Assert.AreEqual("COSMIC_TRANSACTION_REQUIRED",absent.ErrorCode);
            Assert.IsFalse((await Timed("lock-stateless-begin",()=>session.BeginTransactionAsync())).IsError);
            Receipt(await Timed("lock-stateless-acquire",()=>session.AcquireWriteLockAsync(root.Id,Revision(final))),Revision(final));
            Assert.IsFalse((await Timed("lock-stateless-rollback",()=>session.RollbackTransactionAsync())).IsError);
        }
        SamePersistent(final,await Timed("lock-final-unchanged",Outside));
        return new NativeFixtureJourneyProof(9,3,new Dictionary<string,bool>{
            ["heldSdkWriteExclusion"]=true,["truthfulRecordOrDatabaseScope"]=true,["lockAcknowledgementWithoutPersistence"]=true,
            ["unchangedRevisionMetadataAndPersistentValues"]=true,["rollbackReleasesForRealWriter"]=true,["commitReleasesForRealWriter"]=true,
            ["publicReadDoesNotGrantWriteLock"]=true,["originalRevisionRequiredAndFaultsUntilRollback"]=true,["statefulAndStatelessNativeLockSurfaces"]=true});
    }
}
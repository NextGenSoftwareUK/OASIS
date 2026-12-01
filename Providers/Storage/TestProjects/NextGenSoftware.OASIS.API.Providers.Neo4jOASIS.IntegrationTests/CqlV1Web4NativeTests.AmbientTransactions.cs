using System.Transactions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeAmbientTransactionScopeEnlistsOneSessionHeldTransaction(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyAmbientTransactionJourney,
            nativeJourneySuffix:"-ambient-transaction-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyAmbientTransactionJourney(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var checks=0;
        async Task<TValue> Timed<TValue>(string name,Func<Task<TValue>> action)
        {var watch=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,watch.ElapsedMilliseconds);}}
        Holon New(string name){var row=new Holon{Id=Guid.NewGuid(),Name=name,IsActive=true,IsPublic=false};owned.Add(row.Id);return row;}
        // Native verification outside any session and outside the ambient scope: a plain authorized native read.
        async Task<IReadOnlyList<Holon>> Native(Guid id)
        {
            using var outsideScope=new TransactionScope(TransactionScopeOption.Suppress,TransactionScopeAsyncFlowOption.Enabled);
            var query=CosmicQuery<Holon>.Create(CosmicQueryScope.Named(authority).Result).WithReadAccess(access).Result.Where(row=>row.Id==id).Result.Take(2).Result;
            var read=await CosmicLinq.Create(manager,adapter,query,2).Result.ToCosmicListAsync();
            Assert.IsFalse(read.IsError,read.Message+read.Exception);return read.Result;
        }
        async Task<OASISResultList> Inside(CosmicSession session,Guid id)
        {
            var root=session.Linq<Holon>(CosmicQueryTrackingMode.NoTracking,8);
            if(root.IsError)return new OASISResultList(true,root.ErrorCode,root.Message,Array.Empty<Holon>());
            var read=await root.Result.Where(row=>row.Id==id).Take(2).ToCosmicListAsync();
            return new OASISResultList(read.IsError,read.ErrorCode,read.Message+read.Exception,read.IsError?Array.Empty<Holon>():read.Result.ToArray());
        }
        TransactionScope Scope(TransactionScopeOption option=TransactionScopeOption.Required)
            =>new(option,new TransactionOptions{IsolationLevel=System.Transactions.IsolationLevel.ReadCommitted,Timeout=TimeSpan.FromMinutes(2)},TransactionScopeAsyncFlowOption.Enabled);
        CosmicWriteOptions Write()=>new(Guid.NewGuid());

        // 1. Explicit enlistment is required: no ambient -> refusal; un-enlisted write inside a scope -> refusal, nothing dispatched.
        await using var owner=CosmicSession.Create(manager,adapter,access).Result;
        var noAmbient=await owner.EnlistAmbientTransactionAsync();
        Assert.AreEqual("COSMIC_AMBIENT_TRANSACTION_REQUIRED",noAmbient.ErrorCode);checks++;
        var unenlistedRow=New("ambient-unenlisted");
        await using(var bystander=CosmicSession.Create(manager,adapter,access).Result)
        {
            using(var scope=Scope())
            {
                Assert.IsFalse(bystander.Add(unenlistedRow).IsError);
                var refused=await Timed("ambient-unenlisted-write",()=>bystander.SaveChangesAsync(Write()));
                Assert.IsTrue(refused.IsError);Assert.AreEqual(CosmicAmbientTransactions.NotEnlisted,refused.ErrorCode,refused.Message);
                var explicitBegin=await bystander.BeginTransactionAsync();
                Assert.AreEqual("COSMIC_AMBIENT_TRANSACTION_PRESENT",explicitBegin.ErrorCode);
                scope.Complete();
            }
            Assert.IsFalse(bystander.Remove(unenlistedRow).IsError);
        }
        Assert.AreEqual(0,(await Timed("ambient-unenlisted-native",()=>Native(unenlistedRow.Id))).Count);checks+=3;

        // 2. Commit on Complete, with read-your-writes, outside invisibility, distributed refusal and nested scopes.
        var committedRow=New("ambient-commit");var secondStoreRow=New("ambient-second-session");
        var requiresNewIndependent=false;
        using(var scope=Scope())
        {
            var enlisted=await Timed("ambient-enlist",()=>owner.EnlistAmbientTransactionAsync(new CosmicNativeTransactionOptions(32,64)));
            Assert.IsFalse(enlisted.IsError,enlisted.Message+enlisted.Exception);Assert.IsTrue(owner.IsAmbientTransactionEnlisted);
            Assert.AreEqual(CosmicNativeTransactionState.Active,owner.TransactionState);
            Assert.IsFalse((await owner.EnlistAmbientTransactionAsync()).IsError,"Re-enlisting in the same ambient transaction is idempotent.");
            Assert.IsFalse(owner.Add(committedRow).IsError);
            var staged=await Timed("ambient-stage",()=>owner.SaveChangesAsync(Write()));
            Assert.IsFalse(staged.IsError,staged.Message+staged.Exception);Assert.IsFalse(staged.IsSaved);
            var own=await Timed("ambient-read-own-uncommitted",()=>Inside(owner,committedRow.Id));
            Assert.IsFalse(own.IsError,own.Message);Assert.AreEqual("ambient-commit",own.Rows.Single().Name);
            Assert.AreEqual(0,(await Timed("ambient-native-before-commit",()=>Native(committedRow.Id))).Count);
            Assert.AreEqual("COSMIC_AMBIENT_TRANSACTION_OWNED",(await owner.CommitTransactionAsync()).ErrorCode);
            Assert.AreEqual("COSMIC_AMBIENT_TRANSACTION_OWNED",(await owner.RollbackTransactionAsync()).ErrorCode);
            checks+=6;

            // A second session (same or another store) in the same ambient transaction would be distributed: refused before any write.
            await using(var second=CosmicSession.Create(manager,adapter,access).Result)
            {
                var distributed=await Timed("ambient-second-enlist",()=>second.EnlistAmbientTransactionAsync());
                Assert.IsTrue(distributed.IsError);Assert.AreEqual(CosmicAmbientTransactions.DistributedUnsupported,distributed.ErrorCode,distributed.Message);
                Assert.IsNull(second.TransactionState,"The refused session opened no native transaction.");
                Assert.IsFalse(second.Add(secondStoreRow).IsError);
                var write=await Timed("ambient-second-write",()=>second.SaveChangesAsync(Write()));
                Assert.IsTrue(write.IsError);Assert.AreEqual(CosmicAmbientTransactions.DistributedUnsupported,write.ErrorCode,write.Message);
                Assert.IsFalse(second.Remove(secondStoreRow).IsError);
            }
            checks+=3;

            // Nested Required joins the same transaction: the enlisted session keeps working in it.
            using(var inner=Scope(TransactionScopeOption.Required))
            {
                committedRow.Name="ambient-commit-nested";
                var nested=await Timed("ambient-nested-required-stage",()=>owner.SaveChangesAsync(Write()));
                Assert.IsFalse(nested.IsError,nested.Message+nested.Exception);Assert.IsFalse(nested.IsSaved);
                inner.Complete();
            }
            checks++;

            // RequiresNew starts a different transaction: the enlisted session is refused there; another session may own
            // the new transaction (it is a separate single-store transaction, not a distributed one).
            using(var inner=Scope(TransactionScopeOption.RequiresNew))
            {
                var mismatch=await Inside(owner,committedRow.Id);
                Assert.AreEqual("COSMIC_AMBIENT_TRANSACTION_MISMATCH",mismatch.ErrorCode,mismatch.Message);
                var refusedWrite=await owner.SaveChangesAsync(Write());
                Assert.AreEqual("COSMIC_AMBIENT_TRANSACTION_MISMATCH",refusedWrite.ErrorCode,refusedWrite.Message);
                if(authority!=ProviderType.SQLLiteDBOASIS)
                {
                    // SQLite is single-writer (held owners use BEGIN IMMEDIATE), so a second held owner cannot open while the outer one is held.
                    await using var independent=CosmicSession.Create(manager,adapter,access).Result;
                    var own2=await Timed("ambient-requires-new-enlist",()=>independent.EnlistAmbientTransactionAsync());
                    Assert.IsFalse(own2.IsError,own2.Message+own2.Exception);
                    var isolated=await Timed("ambient-requires-new-read",()=>Inside(independent,committedRow.Id));
                    Assert.IsFalse(isolated.IsError,isolated.Message);
                    Assert.AreEqual(0,isolated.Rows.Length,"The independent transaction cannot see the outer uncommitted write.");
                    inner.Dispose();
                    Assert.IsFalse(independent.IsAmbientTransactionEnlisted);Assert.IsNull(independent.TransactionState);
                    Assert.IsFalse(independent.LastAmbientTransactionOutcome.IsError,independent.LastAmbientTransactionOutcome.Message);
                    requiresNewIndependent=true;
                }
                else inner.Complete();
            }
            Assert.AreEqual(CosmicNativeTransactionState.Active,owner.TransactionState,"The outer enlistment is unaffected by the inner RequiresNew scope.");
            checks+=2;

            // Suppress has no ambient transaction: the enlisted session is refused; another session sees only committed state.
            using(var inner=Scope(TransactionScopeOption.Suppress))
            {
                Assert.AreEqual("COSMIC_AMBIENT_TRANSACTION_MISMATCH",(await Inside(owner,committedRow.Id)).ErrorCode);
                await using var reader=CosmicSession.Create(manager,adapter,access).Result;
                var outside=await Timed("ambient-other-session-suppressed",()=>Inside(reader,committedRow.Id));
                Assert.IsFalse(outside.IsError,outside.Message);Assert.AreEqual(0,outside.Rows.Length);
                inner.Complete();
            }
            checks+=2;
            var stillOwn=await Inside(owner,committedRow.Id);Assert.IsFalse(stillOwn.IsError,stillOwn.Message);
            Assert.AreEqual("ambient-commit-nested",stillOwn.Rows.Single().Name);
            scope.Complete();
            var watch=System.Diagnostics.Stopwatch.StartNew();scope.Dispose();timings.Add("ambient-complete-dispose",watch.ElapsedMilliseconds);
        }
        Assert.IsFalse(owner.IsAmbientTransactionEnlisted);Assert.IsNull(owner.TransactionState);
        var outcome=owner.LastAmbientTransactionOutcome;Assert.IsNotNull(outcome);Assert.IsFalse(outcome.IsError,outcome.Message+outcome.Exception);Assert.IsTrue(outcome.IsSaved);
        var nativeCommitted=(await Timed("ambient-native-after-commit",()=>Native(committedRow.Id))).Single();
        Assert.AreEqual("ambient-commit-nested",nativeCommitted.Name);
        Assert.IsTrue(HolonChangeTracking.TryGetAcceptedRevision(committedRow,authority,out var accepted),"The caller receives the committed revision.");
        Assert.AreEqual(CosmicConcurrency.GetProviderRevisionId(nativeCommitted,authority),accepted);
        Assert.AreEqual(CosmicEntityState.Unchanged,owner.State(committedRow).Result);
        Assert.AreEqual(0,(await Native(secondStoreRow.Id)).Count,"The refused second session wrote nothing.");
        checks+=5;

        // 3. Dispose without Complete rolls back natively and leaves the caller unaccepted.
        var rolledRow=New("ambient-rollback");
        using(var scope=Scope())
        {
            Assert.IsFalse((await owner.EnlistAmbientTransactionAsync()).IsError);
            Assert.IsFalse(owner.Add(rolledRow).IsError);
            var staged=await Timed("ambient-rollback-stage",()=>owner.SaveChangesAsync(Write()));
            Assert.IsFalse(staged.IsError,staged.Message+staged.Exception);
            Assert.AreEqual(1,(await Inside(owner,rolledRow.Id)).Rows.Length);
            var watch=System.Diagnostics.Stopwatch.StartNew();scope.Dispose();timings.Add("ambient-dispose-rollback",watch.ElapsedMilliseconds);
        }
        Assert.IsFalse(owner.IsAmbientTransactionEnlisted);Assert.IsNull(owner.TransactionState);
        Assert.IsFalse(owner.LastAmbientTransactionOutcome.IsError,owner.LastAmbientTransactionOutcome.Message);
        Assert.AreEqual(0,(await Timed("ambient-native-after-rollback",()=>Native(rolledRow.Id))).Count);
        Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(rolledRow,authority,out _));
        Assert.AreEqual(CosmicEntityState.Added,owner.State(rolledRow).Result,"Rollback preserves the pending caller edit.");
        Assert.IsFalse(owner.Remove(rolledRow).IsError);
        checks+=4;

        // 4. An incomplete nested Required scope dooms the whole transaction, as in EF/System.Transactions.
        var doomedRow=New("ambient-doomed");
        var aborted=false;
        try
        {
            using var scope=Scope();
            Assert.IsFalse((await owner.EnlistAmbientTransactionAsync()).IsError);
            Assert.IsFalse(owner.Add(doomedRow).IsError);
            Assert.IsFalse((await owner.SaveChangesAsync(Write())).IsError);
            using(Scope(TransactionScopeOption.Required)){/* not completed */}
            scope.Complete();
        }
        catch(TransactionAbortedException){aborted=true;}
        Assert.IsTrue(aborted,"Completing the outer scope after an incomplete inner Required scope aborts.");
        Assert.IsNull(owner.TransactionState);
        Assert.AreEqual(0,(await Timed("ambient-native-after-doomed",()=>Native(doomedRow.Id))).Count);
        Assert.IsFalse(owner.Remove(doomedRow).IsError);
        checks+=3;

        return new NativeFixtureJourneyProof(checks,1,new Dictionary<string,bool>{
            ["explicitEnlistmentRequired"]=true,["unenlistedWriteRefusedBeforeDispatch"]=true,["explicitBeginInsideAmbientRefused"]=true,
            ["commitOnCompleteVerifiedNatively"]=true,["rollbackOnDisposeVerifiedNatively"]=true,["readOwnUncommittedInsideScope"]=true,
            ["otherSessionCannotSeeUntilCommit"]=true,["secondSessionEnlistRefusedDistributed"]=true,["secondSessionWriteRefusedDistributed"]=true,
            ["scopeOwnsCommitAndRollback"]=true,["nestedRequiredJoins"]=true,["nestedRequiredIncompleteAborts"]=true,
            ["requiresNewRefusesEnlistedSession"]=true,["requiresNewIndependentEnlistment"]=requiresNewIndependent,["suppressRefusesEnlistedSession"]=true,
            ["callerAcceptsCommittedRevision"]=true,["rollbackPreservesPendingCaller"]=true});
    }

    private sealed record OASISResultList(bool IsError,string ErrorCode,string Message,Holon[] Rows);
}

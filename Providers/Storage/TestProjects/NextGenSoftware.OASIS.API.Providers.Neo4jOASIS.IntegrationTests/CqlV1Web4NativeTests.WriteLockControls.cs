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
    // Managed contract controls only. Native acceptance below uses real providers.
    private sealed class WriteLockControlProvider:ICosmicQueryStorageProvider,ICosmicNativeTransactionStorageProvider
    {
        internal WriteLockControlOwner Owner=null!;
        public ProviderType QueryProviderType=>ProviderType.MongoDBOASIS;
        public CosmicQueryCapabilities QueryCapabilities=>null!; // No query execution is admitted by these controls.
        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
            =>throw new InvalidOperationException("A managed lock control must never execute a storage query.");
        public Task<OASISResult<ICosmicNativeTransactionCommands>> OpenCosmicNativeTransactionAsync(CosmicQueryReadAccess access,CosmicNativeTransactionOptions options,CancellationToken token=default)
            =>Task.FromResult(new OASISResult<ICosmicNativeTransactionCommands>(Owner));
    }
    private class WriteLockControlOwner:ICosmicNativeTransactionCommands
    {
        internal readonly WriteLockControlProvider Provider;
        internal readonly Holon Record;
        internal int Reads,Commits,Rollbacks;
        internal WriteLockControlOwner(WriteLockControlProvider provider,Guid actor)
        {
            Provider=provider;Access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
            Record=new Holon{Id=Guid.NewGuid(),CreatedByAvatarId=actor,Name="control",IsActive=true};
            CosmicConcurrency.SetProviderRevisionId(Record,Authority,Guid.NewGuid());
        }
        public ProviderType Authority=>Provider.QueryProviderType;
        public CosmicQueryReadAccess Access {get;}
        public ICosmicQueryStorageProvider ReadsProvider=>Provider;
        ICosmicQueryStorageProvider ICosmicNativeTransactionCommands.Reads=>ReadsProvider;
        public Task<OASISResult<IHolon>> ReadAuthorityRecordAsync(Guid id,CancellationToken token)
        {Reads++;return Task.FromResult(new OASISResult<IHolon>(HolonChangeTracking.Clone(Record)){IsLoaded=true});}
        public Task<OASISResult<CosmicStagedUnitOfWork>> StageUnitOfWorkAsync(ConditionalHolonUnitOfWorkRequest request,CancellationToken token)
            =>throw new InvalidOperationException("Managed lock controls do not stage persistence.");
        public Task CommitAsync(CancellationToken token){Commits++;return Task.CompletedTask;}
        public Task RollbackAsync(CancellationToken token){Rollbacks++;return Task.CompletedTask;}
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    private sealed class WriteLockControlCommands:WriteLockControlOwner,ICosmicNativePessimisticWriteLockCommands
    {
        internal int Locks;
        internal bool MutateAcknowledgement;
        internal WriteLockControlCommands(WriteLockControlProvider provider,Guid actor):base(provider,actor){}
        public CosmicPessimisticWriteLockScope WriteLockScope=>CosmicPessimisticWriteLockScope.Record;
        public Task<OASISResult<IHolon>> AcquireWriteLockAsync(Guid id,Guid expectedRevision,CancellationToken token)
        {
            Locks++;
            if(!MutateAcknowledgement)return Task.FromResult(new OASISResult<IHolon>{IsError=true,ErrorCount=1,ErrorCode="CONTROL_NATIVE_LOCK_FAILURE",Message="Deliberate native lock refusal."});
            var changed=HolonChangeTracking.Clone(Record);changed.Name="invalid-lock-mutation";
            return Task.FromResult(new OASISResult<IHolon>(changed){IsLoaded=true});
        }
    }
    private static HolonManager WriteLockControlManager()
    {
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2}};
        return new HolonManager(null,dna,new ProviderManager(null,dna));
    }

    [TestMethod]
    public async Task PessimisticWriteLockAdmissionRefusesUnsupportedOwnerWithoutDispatch()
    {
        var provider=new WriteLockControlProvider();var actor=Guid.NewGuid();
        var owner=new WriteLockControlOwner(provider,actor);provider.Owner=owner;
        var opened=await CosmicNativeTransaction.BeginAsync(WriteLockControlManager(),provider,owner.Access);
        Assert.IsFalse(opened.IsError,opened.Message+opened.Exception);await using var transaction=opened.Result;
        var revision=CosmicConcurrency.GetProviderRevisionId(owner.Record,owner.Authority)!.Value;
        var invalid=await transaction.AcquireWriteLockAsync(Guid.Empty,revision);
        Assert.IsTrue(invalid.IsError);Assert.AreEqual("COSMIC_WRITE_LOCK_INTENT_INVALID",invalid.ErrorCode);
        var unsupported=await transaction.AcquireWriteLockAsync(owner.Record.Id,revision);
        Assert.IsTrue(unsupported.IsError);Assert.AreEqual("COSMIC_WRITE_LOCK_UNSUPPORTED",unsupported.ErrorCode);
        Assert.AreEqual(0,owner.Reads);Assert.AreEqual(CosmicNativeTransactionState.Active,transaction.State);
        Assert.IsFalse(unsupported.IsSaved);Assert.IsFalse(unsupported.HasAnyHolonsChanged);
        Assert.IsFalse((await transaction.RollbackAsync()).IsError);Assert.AreEqual(1,owner.Rollbacks);
        // Compile the POCO surface without a fabricated provider or business-object read grant.
        Func<CosmicPocoContext<HeldPlainRecord>,Guid,Guid,CancellationToken,Task<OASISResult<CosmicPessimisticWriteLock>>> pocoSurface=
            (context,id,tokenRevision,cancellation)=>context.AcquireWriteLockAsync(id,tokenRevision,cancellation);
        Assert.IsNotNull(pocoSurface);
    }

    [TestMethod]
    public async Task PessimisticWriteLockNativeFailureAndMutationRequireRollback()
    {
        foreach(var mutation in new[]{false,true})
        {
            var provider=new WriteLockControlProvider();var owner=new WriteLockControlCommands(provider,Guid.NewGuid()){MutateAcknowledgement=mutation};provider.Owner=owner;
            var opened=await CosmicNativeTransaction.BeginAsync(WriteLockControlManager(),provider,owner.Access);
            Assert.IsFalse(opened.IsError,opened.Message+opened.Exception);await using var transaction=opened.Result;
            var result=await transaction.AcquireWriteLockAsync(owner.Record.Id,CosmicConcurrency.GetProviderRevisionId(owner.Record,owner.Authority)!.Value);
            Assert.IsTrue(result.IsError);Assert.AreEqual(mutation?"COSMIC_WRITE_LOCK_MUTATION_INVALID":"CONTROL_NATIVE_LOCK_FAILURE",result.ErrorCode);
            Assert.AreEqual(1,owner.Reads);Assert.AreEqual(1,owner.Locks);
            Assert.AreEqual(CosmicNativeTransactionState.Faulted,transaction.State);
            Assert.IsFalse(result.IsSaved);Assert.IsFalse(result.HasAnyHolonsChanged);
            Assert.IsTrue((await transaction.CommitAsync()).IsError);Assert.AreEqual(0,owner.Commits);
            Assert.IsFalse((await transaction.RollbackAsync()).IsError);Assert.AreEqual(1,owner.Rollbacks);
            Assert.AreEqual("control",owner.Record.Name,"A private lock acknowledgement cannot publish a caller mutation.");
        }
    }
}
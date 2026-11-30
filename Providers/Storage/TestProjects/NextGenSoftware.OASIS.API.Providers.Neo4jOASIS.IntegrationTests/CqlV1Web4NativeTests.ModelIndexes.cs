using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    private sealed class IndexModelHolon:Holon
    {public IndexModelHolon(){} public string CustomScalar {get;set;}="";}
    private sealed class IndexHostAdmission:ICosmicNativeIndexOperatorAdmission
    {
        private readonly bool allowed;
        public int Calls;
        public IndexHostAdmission(bool allowed){this.allowed=allowed;}
        public Task<OASISResult<bool>> AuthorizeSchemaAsync(ProviderType provider,CosmicNativeIndexOperation operation,CancellationToken cancellationToken)
        {Calls++;return Task.FromResult(new OASISResult<bool>(allowed));}
    }
    private sealed class IndexAdmissionProbe:ICosmicNativeIndexSchemaProvider
    {
        public int Calls;
        public ProviderType NativeIndexProviderType=>ProviderType.SQLLiteDBOASIS;
        public Task<OASISResult<CosmicNativeIndexReceipt>> ExecuteNativeModelIndexAsync(CosmicNativeIndexSpecification specification,CosmicNativeIndexOperation operation,CancellationToken cancellationToken=default)
        {Calls++;throw new InvalidOperationException("Denied admission must never reach the native provider.");}
    }
    [TestMethod]
    public void ModelIndexesFreezeCanonicalNonuniqueCollectionWideDeclarations()
    {
        var builder=new CosmicModelBuilder();builder.Entity<IndexModelHolon>().HasIndex("by_name_version",row=>row.Name,row=>row.Version);
        var first=builder.Build();Assert.IsFalse(first.IsError,first.Message+first.Exception);
        builder.Entity<IndexModelHolon>().HasIndex("by_name_version",row=>row.Description);
        var second=builder.Build();Assert.IsFalse(second.IsError,second.Message+second.Exception);
        CollectionAssert.AreEqual(new[]{"Name","Version"},first.Result.Indexes.Single().Fields.ToArray());
        CollectionAssert.AreEqual(new[]{"Description"},second.Result.Indexes.Single().Fields.ToArray());
        Assert.AreEqual("CollectionWide",first.Result.Indexes.Single().Scope);Assert.IsFalse(first.Result.Indexes.Single().IsUnique);
        CollectionAssert.AreEqual(new[]{"Name","Version"},first.Result.WithoutQueryFilters().Indexes.Single().Fields.ToArray());
        Assert.ThrowsException<ArgumentException>(()=>builder.Entity<IndexModelHolon>().HasIndex("metadata",row=>row.CustomScalar));
        Assert.ThrowsException<ArgumentException>(()=>builder.Entity<IndexModelHolon>().HasIndex("expression",row=>row.Name.ToUpperInvariant()));
        Assert.ThrowsException<ArgumentException>(()=>builder.Entity<IndexModelHolon>().HasIndex("duplicate",row=>row.Name,row=>row.Name));
    }
    [TestMethod]
    public async Task ModelIndexOperatorDenialAndUndefinedOperationsNeverDispatch()
    {
        var builder=new CosmicModelBuilder();builder.Entity<Holon>().HasIndex("by_name",row=>row.Name);
        var model=builder.Build().Result;var probe=new IndexAdmissionProbe();var authority=new IndexHostAdmission(false);
        var schema=new CosmicNativeIndexOperator(model,probe,authority);
        var denied=await schema.ExecuteAsync(model.Indexes.Single(),CosmicNativeIndexOperation.Create);
        Assert.IsTrue(denied.IsError);Assert.AreEqual("COSMIC_MODEL_INDEX_OPERATOR_REQUIRED",denied.ErrorCode);
        Assert.AreEqual(0,probe.Calls);Assert.AreEqual(1,authority.Calls);
        Assert.IsTrue((await schema.ExecuteAsync(model.Indexes.Single(),(CosmicNativeIndexOperation)99)).IsError);
        var other=new CosmicModelBuilder();other.Entity<Holon>().HasIndex("by_name",row=>row.Name);
        Assert.IsTrue((await schema.ExecuteAsync(other.Build().Result.Indexes.Single(),CosmicNativeIndexOperation.Drop)).IsError);
        Assert.AreEqual(0,probe.Calls);Assert.AreEqual(1,authority.Calls);
    }
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeModelIndexesCreateInspectDropWithoutChangingDataOrActorVisibility(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyModelIndexes,
            nativeJourneySuffix:"-model-index-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyModelIndexes(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();
        var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;var scope=CosmicQueryScope.Named(authority).Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var clock=Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}}
        var row=new Holon{Id=Guid.NewGuid(),Name="model_index_"+Guid.NewGuid().ToString("N"),Description="unchanged",
            CreatedByAvatarId=actor,CreatedDate=DateTime.UtcNow,IsActive=true,IsPublic=false,IsNewHolon=true,Version=1,VersionId=Guid.NewGuid()};
        owned.Add(row.Id);
        // Use the shipping authorized owned save path: in particular Neo4j must create the real CQL projection relationship.
        var request=new ConditionalHolonUnitOfWorkRequest(new ConditionalHolonWrite(Guid.NewGuid(),actor,authority,
            new[]{new HolonWriteCondition(row.Id,null)}),new[]{new ConditionalHolonUnitOfWorkEntry(row,ConditionalHolonOperation.Save)});
        var opened=await CosmicNativeTransaction.BeginAsync(manager,adapter,access);Assert.IsFalse(opened.IsError,opened.Message+opened.Exception);
        await using(var transaction=opened.Result)
        {
            var staged=await Timed("index-row-stage",()=>transaction.StageAsync(request));Assert.IsFalse(staged.IsError,staged.Message+staged.Exception);
            var saved=await Timed("index-row-commit",()=>transaction.CommitAsync());Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        async Task<IReadOnlyList<Holon>> Read(CosmicQueryReadAccess policy)
        {
            var query=CosmicQuery<Holon>.Create(scope).WithReadAccess(policy).Result.Where(entity=>entity.Id==row.Id).Result.Take(2).Result;
            var source=CosmicLinq.Create(manager,adapter,query,maximumResults:4);Assert.IsFalse(source.IsError,source.Message);
            var result=await source.Result.ToCosmicListAsync();Assert.IsFalse(result.IsError,result.Message+result.Exception);return result.Result;
        }
        var foreign=CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result;
        var before=(await Timed("index-owner-before",()=>Read(access))).Single();
        Assert.AreEqual(0,(await Timed("index-foreign-before",()=>Read(foreign))).Count);
        var revision=CosmicConcurrency.GetProviderRevisionId(before,authority);Assert.IsTrue(revision.HasValue);
        var builder=new CosmicModelBuilder();builder.Entity<Holon>().HasIndex("native_fixture",entity=>entity.Name,entity=>entity.Version,entity=>entity.IsPublic);
        var model=builder.Build();Assert.IsFalse(model.IsError,model.Message+model.Exception);
        var schema=new CosmicNativeIndexOperator(model.Result,(ICosmicNativeIndexSchemaProvider)provider,new IndexHostAdmission(true));
        var declaration=model.Result.Indexes.Single();
        var baselineBuilder = new CosmicModelBuilder();
        baselineBuilder.Entity<Holon>();
        var baseline = baselineBuilder.Build();
        Assert.IsFalse(baseline.IsError, baseline.Message);
        var indexProvider = (ICosmicNativeIndexSchemaProvider)provider;
        var migration = CosmicNativeIndexMigrationPlan.Compare(baseline.Result, model.Result, authority);
        var addition = migration.Additions.Single().NativeName;
        Assert.AreEqual(migration.PlanFingerprint,
            CosmicNativeIndexMigrationPlan.Compare(baseline.Result, model.Result, authority).PlanFingerprint);
        var admitted = new IndexHostAdmission(true);
        var invalid = await migration.ExecuteAdditionAsync(addition, CosmicNativeIndexOperation.Drop, indexProvider, admitted);
        Assert.AreEqual("COSMIC_MODEL_INDEX_MIGRATION_INVALID", invalid.ErrorCode);
        Assert.AreEqual(0, admitted.Calls);
        try
        {
            var absent = await Timed("index-catalog-before", () => migration.InspectAsync(indexProvider, admitted));
            Assert.IsFalse(absent.IsError, absent.Message + absent.Exception);
            Assert.AreEqual(migration.PlanFingerprint, absent.Result.PlanFingerprint);
            Assert.AreEqual(authority, absent.Result.Provider);
            Assert.AreEqual(0, absent.Result.RetirementCandidates.Count);
            var absentAddition = absent.Result.Additions.Single();
            Assert.AreEqual(addition, absentAddition.Specification.NativeName);
            Assert.IsFalse(absentAddition.Exists);
            Assert.IsFalse(absentAddition.SchemaChanged);
            var denied=await Timed("index-operator-denied",()=>migration.ExecuteAdditionAsync(addition,CosmicNativeIndexOperation.Create,indexProvider,new IndexHostAdmission(false)));
            Assert.IsTrue(denied.IsError);Assert.AreEqual("COSMIC_MODEL_INDEX_OPERATOR_REQUIRED",denied.ErrorCode);
            var callsBeforeWrongPlan = admitted.Calls;
            var wrongPlan = await migration.ApplyAdditionsAsync(new string('0', 64), indexProvider, admitted);
            Assert.AreEqual("COSMIC_MODEL_INDEX_MIGRATION_INVALID", wrongPlan.ErrorCode);
            Assert.AreEqual(callsBeforeWrongPlan, admitted.Calls);
            var create = await Timed("index-create", () => migration.ApplyAdditionsAsync(migration.PlanFingerprint, indexProvider, admitted));
            Assert.IsFalse(create.IsError, create.Message + create.Exception);
            Assert.AreEqual(migration.PlanFingerprint, create.Result.PlanFingerprint);
            Assert.IsNull(create.Result.UnconfirmedNativeName);
            var createdIndex = create.Result.Confirmed.Single();
            Assert.IsTrue(createdIndex.Exists);
            Assert.IsTrue(createdIndex.SchemaChanged);
            Assert.IsFalse(create.IsSaved);
            Assert.AreEqual("CollectionWide", createdIndex.Specification.Scope);
            Assert.IsFalse(createdIndex.Specification.OptimizerUsageProven);
            Assert.IsFalse(createdIndex.Specification.IsUnique);
            var present=await Timed("index-catalog-created",()=>migration.ExecuteAdditionAsync(addition,CosmicNativeIndexOperation.Inspect,indexProvider,admitted));
            Assert.IsFalse(present.IsError,present.Message+present.Exception);Assert.IsTrue(present.Result.Exists);Assert.IsFalse(present.Result.SchemaChanged);
            Assert.AreEqual(createdIndex.Specification.NativeName, present.Result.Specification.NativeName);
            var after=(await Timed("index-owner-after",()=>Read(access))).Single();
            Assert.AreEqual(before.Name,after.Name);Assert.AreEqual(before.Description,after.Description);Assert.AreEqual(before.Version,after.Version);
            Assert.AreEqual(before.VersionId,after.VersionId);Assert.AreEqual(before.CreatedByAvatarId,after.CreatedByAvatarId);
            Assert.AreEqual(revision,CosmicConcurrency.GetProviderRevisionId(after,authority));
            Assert.AreEqual(0,(await Timed("index-foreign-after",()=>Read(foreign))).Count);
            var retirement = CosmicNativeIndexMigrationPlan.Compare(model.Result, baseline.Result, authority);
            Assert.AreNotEqual(migration.PlanFingerprint, retirement.PlanFingerprint);
            var callsBeforeRetainedDrop = admitted.Calls;
            var retained = await retirement.ApplyRetirementsAsync(retirement.PlanFingerprint,
                new[] { addition }, new[] { model.Result }, indexProvider, admitted);
            Assert.AreEqual("COSMIC_MODEL_INDEX_MIGRATION_RETAINED", retained.ErrorCode);
            Assert.AreEqual(callsBeforeRetainedDrop, admitted.Calls);
            var stillPresent = await retirement.InspectAsync(indexProvider, admitted);
            Assert.IsFalse(stillPresent.IsError, stillPresent.Message + stillPresent.Exception);
            Assert.AreEqual(retirement.PlanFingerprint, stillPresent.Result.PlanFingerprint);
            Assert.AreEqual(0, stillPresent.Result.Additions.Count);
            var retirementCandidate = stillPresent.Result.RetirementCandidates.Single();
            Assert.AreEqual(addition, retirementCandidate.Specification.NativeName);
            Assert.IsTrue(retirementCandidate.Exists);
            Assert.IsFalse(retirementCandidate.SchemaChanged);
            var invalidReview = await retirement.ApplyRetirementsAsync(retirement.PlanFingerprint,
                new[] { "unknown-index" }, Array.Empty<CosmicModel>(), indexProvider, admitted);
            Assert.AreEqual("COSMIC_MODEL_INDEX_MIGRATION_INVALID", invalidReview.ErrorCode);
            var drop = await Timed("index-drop", () => retirement.ApplyRetirementsAsync(retirement.PlanFingerprint,
                new[] { addition }, Array.Empty<CosmicModel>(), indexProvider, admitted));
            Assert.IsFalse(drop.IsError, drop.Message + drop.Exception);
            Assert.AreEqual(retirement.PlanFingerprint, drop.Result.PlanFingerprint);
            Assert.IsNull(drop.Result.UnconfirmedNativeName);
            var retiredIndex = drop.Result.Confirmed.Single();
            Assert.AreEqual(addition, retiredIndex.Specification.NativeName);
            Assert.IsFalse(retiredIndex.Exists);
            Assert.IsTrue(retiredIndex.SchemaChanged);
            var removed=await Timed("index-catalog-removed",()=>schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect));
            Assert.IsFalse(removed.IsError,removed.Message+removed.Exception);Assert.IsFalse(removed.Result.Exists);
            await VerifyPhysicalIndexDeploymentHistory(manager, adapter, access, migration, addition, owned);
        }
        finally
        {
            // Inspect the exact full specification after any ambiguous server acknowledgement; never remove by prefix.
            var current=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect);
            Assert.IsFalse(current.IsError,current.Message+current.Exception);
            if(current.Result.Exists)
            {
                var cleanup=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Drop);
                Assert.IsFalse(cleanup.IsError,cleanup.Message+cleanup.Exception);Assert.IsFalse(cleanup.Result.Exists);
            }
        }
        return new NativeFixtureJourneyProof(7,7,new Dictionary<string,bool>{
            ["frozenCanonicalIndexModel"]=true,["realNativeCreateAndCatalog"]=true,["fullSpecificationOwnedCleanup"]=true,
            ["collectionWideNonuniqueProfile"]=true,["unchangedPersistentValuesAndRevision"]=true,["actorVisibilityUnchanged"]=true,
            ["operatorAdmissionRequired"]=true,["optimizerUsageNotClaimed"]=true,["physicalMigrationAdditionAdmission"]=true,["physicalMigrationRetirementGuard"]=true,["physicalMigrationInspection"]=true,["physicalMigrationPlanFingerprint"]=true,["physicalMigrationApplyAdditions"]=true,["physicalMigrationApplyRetirements"]=true,["physicalIndexDeploymentHistory"]=true,["publicIndexDeploymentHost"]=true});
    }

    // The hosted CI fixture owns the entire isolated store and this lease never crosses processes.
    private sealed class PhysicalIndexFixtureLease : ICosmicPhysicalIndexDeploymentLease, IAsyncDisposable
    {
        private readonly System.Threading.SemaphoreSlim gate = new(1, 1);

        public async Task<IAsyncDisposable> AcquireAsync(Guid binding, System.Threading.CancellationToken token)
        {
            Assert.AreNotEqual(Guid.Empty, binding);
            await gate.WaitAsync(token);
            return new Release(gate);
        }

        public ValueTask DisposeAsync()
        {
            gate.Dispose();
            return default;
        }

        private sealed class Release : IAsyncDisposable
        {
            private readonly System.Threading.SemaphoreSlim gate;
            public Release(System.Threading.SemaphoreSlim gate) => this.gate = gate;
            public ValueTask DisposeAsync()
            {
                gate.Release();
                return default;
            }
        }
    }

    private sealed class PhysicalIndexRecoveryAdmission : ICosmicNativeIndexOperatorAdmission
    {
        public int Inspections { get; private set; }

        public Task<OASISResult<bool>> AuthorizeSchemaAsync(ProviderType provider,
            CosmicNativeIndexOperation operation, System.Threading.CancellationToken token)
        {
            Assert.AreEqual(CosmicNativeIndexOperation.Inspect, operation);
            Inspections++;
            return Task.FromResult(new OASISResult<bool>(true));
        }
    }

    private static async Task VerifyPhysicalIndexDeploymentHistory(HolonManager manager,
        ICosmicQueryStorageProvider adapter, CosmicQueryReadAccess access, CosmicNativeIndexMigrationPlan plan,
        string indexName, List<Guid> owned)
    {
        // Enroll only this disposable fixture store before checking its held transaction identity.
        var enrolled = await ((ICosmicStorageIdentityProvider)adapter).CaptureStorageIdentityAsync();
        Assert.IsFalse(enrolled.IsError, enrolled.Message + enrolled.Exception);
        var opened = await CosmicNativeTransaction.BeginAsync(manager, adapter, access);
        Assert.IsFalse(opened.IsError, opened.Message + opened.Exception);
        string storageFingerprint;
        await using (var native = opened.Result)
        {
            var identity = await native.ReadStorageIdentityAsync(default);
            Assert.IsFalse(identity.IsError, identity.Message + identity.Exception);
            storageFingerprint = native.StorageIdentity.BindingFingerprint;
            Assert.AreEqual(enrolled.Result.BindingFingerprint, storageFingerprint);
        }

        var binding = Guid.NewGuid();
        var deployment = Guid.NewGuid();
        owned.Add(deployment);
        var admission = new IndexHostAdmission(true);
        await using var lease = new PhysicalIndexFixtureLease();
        var host = new CosmicPhysicalIndexDeploymentHost(manager, adapter, access, plan, binding,
            storageFingerprint, admission, lease);
        var started = await host.StartAsync(deployment, CosmicNativeIndexOperation.Create, new[] { indexName },
            Guid.NewGuid(), default);
        Assert.IsFalse(started.IsError, started.Message + started.Exception);
        Assert.IsTrue(started.IsSaved);
        Assert.AreEqual(deployment, started.Result.Id);
        Assert.AreEqual(plan.PlanFingerprint, started.Result.PlanFingerprint);
        Assert.AreEqual(0, started.Result.Evidence.Count);
        var revision = started.Result.NativeRevision;
        var advanced = await host.AdvanceAsync(deployment, revision, Array.Empty<CosmicModel>(), default);
        Assert.IsFalse(advanced.IsError, advanced.Message + advanced.Exception);
        Assert.IsTrue(advanced.IsSaved);
        Assert.IsTrue(advanced.Result.Complete);
        Assert.AreEqual(CosmicPhysicalIndexDeploymentEvidence.NativeAcknowledgment, advanced.Result.Evidence.Single());
        Assert.AreNotEqual(revision, advanced.Result.NativeRevision);
        Assert.AreEqual(1, admission.Calls);

        var stale = await host.AdvanceAsync(deployment, revision, Array.Empty<CosmicModel>(), default);
        Assert.AreEqual("COSMIC_INDEX_DEPLOYMENT_REVISION_CONFLICT", stale.ErrorCode);
        var current = await host.ReadAsync(deployment);
        Assert.IsFalse(current.IsError, current.Message + current.Exception);
        Assert.IsTrue(current.IsLoaded);
        Assert.IsTrue(current.Result.Complete);
        Assert.AreEqual(advanced.Result.NativeRevision, current.Result.NativeRevision);
        Assert.AreEqual(1, admission.Calls);

        var foreign = CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result;
        var foreignHost = new CosmicPhysicalIndexDeploymentHost(manager, adapter, foreign, plan, binding,
            storageFingerprint, admission, lease);
        var hidden = await foreignHost.ReadAsync(deployment);
        Assert.IsTrue(hidden.IsError || !hidden.IsLoaded);
        Assert.IsNull(hidden.Result);

        // Reconstruct the provider catalog change that survived a lost acknowledgment.
        // Record an intent for a second deployment while the exact desired index is already present.
        var recovery = Guid.NewGuid();
        owned.Add(recovery);
        var recoveryStore = new CosmicPhysicalIndexDeploymentStore(manager, adapter, access, plan, binding, storageFingerprint);
        var recoveryStart = await recoveryStore.CreateAsync(recovery, CosmicNativeIndexOperation.Create, new[] { indexName },
            Guid.NewGuid(), default);
        Assert.IsFalse(recoveryStart.IsError, recoveryStart.Message + recoveryStart.Exception);
        Assert.IsTrue(recoveryStart.IsSaved);
        var pendingId = Guid.NewGuid();
        var pending = await recoveryStore.AdvanceAsync(recovery, recoveryStart.Result.NativeRevision, pendingId,
            checkpoint => checkpoint.RecordIntent(pendingId), default);
        Assert.IsFalse(pending.IsError, pending.Message + pending.Exception);
        Assert.IsTrue(pending.IsSaved);

        var recoveryAdmission = new PhysicalIndexRecoveryAdmission();
        var resumed = new CosmicPhysicalIndexDeploymentHost(manager, adapter, access, plan, binding,
            storageFingerprint, recoveryAdmission, lease);
        var reconciled = await resumed.AdvanceAsync(recovery, pending.Result.NativeRevision, Array.Empty<CosmicModel>(), default);
        Assert.IsFalse(reconciled.IsError, reconciled.Message + reconciled.Exception);
        Assert.IsTrue(reconciled.IsSaved);
        Assert.IsTrue(reconciled.Result.Complete);
        Assert.AreEqual(CosmicPhysicalIndexDeploymentEvidence.CatalogObservation, reconciled.Result.Evidence.Single());
        Assert.AreEqual(1, recoveryAdmission.Inspections);
    }
}

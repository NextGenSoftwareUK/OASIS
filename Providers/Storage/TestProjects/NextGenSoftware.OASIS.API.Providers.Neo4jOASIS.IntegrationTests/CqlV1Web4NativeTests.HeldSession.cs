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
    public sealed class RefusedPublicationHolon:Holon
    {
        [Newtonsoft.Json.JsonIgnore][System.Text.Json.Serialization.JsonIgnore] public bool RejectPublication {get;set;}
        private int quantity;
        [NextGenSoftware.OASIS.API.Core.CustomAttrbiutes.CustomOASISProperty]
        public int Quantity {get=>quantity;set{if(RejectPublication)throw new InvalidOperationException("deliberate owned publication refusal");quantity=value;}}
    }

    public sealed class HeldPlainRecord {public Guid Id {get;set;} public string Name {get;set;}="";public int Score {get;set;}}
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeHeldSessionDefersPublicationAcrossFlushesAndEnlistsQueries(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyHeldSession,
            nativeJourneySuffix:"-held-session-native.json");
    private static async Task<NativeFixtureJourneyProof> VerifyHeldSession(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        async Task<TValue> Timed<TValue>(string name,Func<Task<TValue>> action)
        {var watch=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,watch.ElapsedMilliseconds);}}
        async Task<IReadOnlyList<Holon>> Outside(Guid id)
        {
            var query=CosmicQuery<Holon>.Create(CosmicQueryScope.Named(authority).Result).WithReadAccess(access).Result.Where(row=>row.Id==id).Result.Take(2).Result;
            var read=await CosmicLinq.Create(manager,adapter,query,2).Result.ToCosmicListAsync();
            Assert.IsFalse(read.IsError,read.Message+read.Exception);return read.Result;
        }
        await using var session=CosmicSession.Create(manager,adapter,access).Result;
        var uniqueScope="held-session-"+actor.ToString("N");
        Assert.IsFalse(session.HasUniqueKey<Holon>(uniqueScope,row=>row.Name).IsError);
        Assert.IsFalse(session.SetChangeTrackingStrategy(CosmicChangeTrackingStrategy.ChangedNotifications).IsError);
        var before=0;var after=0;
        Assert.IsFalse(session.SetLifecycle(new CosmicSessionLifecycle((context,token)=>
        {Assert.IsFalse(context.IsCommitted);before++;return Task.FromResult(new OASISResult<bool>(true));},context=>
        {Assert.IsTrue(context.IsCommitted);after++;return Task.FromResult(new OASISResult<bool>(true));})).IsError);
        string name="session-first";
        var rootQuery=session.Linq<Holon>(CosmicQueryTrackingMode.NoTracking,16).Result;
        var precreated=rootQuery.Provider.CreateQuery<Holon>(rootQuery.Expression).Where(row=>row.Name==name).Take(2);
        var future=session.Future(precreated);Assert.IsFalse(future.IsError,future.Message);
        var entity=new Holon{Id=Guid.Empty,Name=name,IsActive=true,IsPublic=false};Assert.IsFalse(session.Add(entity).IsError);
        var began=await Timed("session-begin",()=>session.BeginTransactionAsync(new CosmicNativeTransactionOptions(64,128)));
        Assert.IsFalse(began.IsError,began.Message+began.Exception);
        var first=await Timed("session-first-flush",()=>session.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(first.IsError,first.Message+first.Exception);Assert.IsFalse(first.IsSaved);Assert.AreEqual(Guid.Empty,entity.Id);Assert.AreEqual(0,after);
        var executed=await Timed("session-future",()=>session.ExecuteFuturesAsync());Assert.IsFalse(executed.IsError,executed.Message+executed.Exception);
        Assert.IsFalse(future.Result.Result.IsError,future.Result.Result.Message+future.Result.Result.Exception);
        var planned=future.Result.Result.Result.Single().Id;owned.Add(planned);Assert.AreNotEqual(Guid.Empty,planned);
        entity.Name="local-after-staging";
        var explicitRefreshFlushes=0;Assert.IsFalse(session.SetFlushMode(CosmicFlushMode.Auto,()=>{explicitRefreshFlushes++;return Guid.NewGuid();}).IsError);
        var privateValues=await Timed("session-held-database-values",()=>session.GetDatabaseValuesAsync(entity));
        Assert.IsFalse(privateValues.IsError,privateValues.Message+privateValues.Exception);Assert.IsTrue(privateValues.IsLoaded);Assert.AreEqual(planned,privateValues.Result.Id);Assert.AreEqual(name,privateValues.Result.Name);Assert.AreEqual("local-after-staging",entity.Name);Assert.AreEqual(Guid.Empty,entity.Id);Assert.AreEqual(CosmicEntityState.Detached,session.State(privateValues.Result).Result);Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(entity,authority,out _));
        var refreshed=await Timed("session-held-staged-reload",()=>session.ReloadAsync(entity));
        Assert.IsFalse(refreshed.IsError,refreshed.Message+refreshed.Exception);Assert.AreSame(entity,refreshed.Result);Assert.AreEqual(name,entity.Name);Assert.AreEqual(Guid.Empty,entity.Id);Assert.AreEqual(0,entity.Version);Assert.AreEqual(CosmicEntityState.Added,session.State(entity).Result);Assert.AreEqual(0,explicitRefreshFlushes);Assert.AreEqual(1,session.TransactionOperationIds.Count);Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(entity,authority,out _));
        Assert.IsFalse(session.SetFlushMode(CosmicFlushMode.Explicit).IsError);
        var keyRead=await Timed("session-held-unique-key",()=>session.FindByKeyAsync<Holon>(uniqueScope,name));
        Assert.IsFalse(keyRead.IsError,keyRead.Message+keyRead.Exception);Assert.AreSame(entity,keyRead.Result);
        var tracked=await Timed("session-tracked-read",()=>precreated.AsCosmicTracking().ToCosmicListAsync());
        Assert.IsFalse(tracked.IsError,tracked.Message+tracked.Exception);Assert.AreSame(entity,tracked.Result.Single());
        Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(entity,authority,out _));
        Assert.AreEqual(0,(await Timed("session-outside-invisible",()=>Outside(planned))).Count);
        var count=await Timed("session-held-count",()=>precreated.ToCosmicCountAsync());
        Assert.IsFalse(count.IsError,count.Message+count.Exception);Assert.AreEqual(1,count.Result);
        var any=await Timed("session-held-any",()=>precreated.ToCosmicAnyAsync());
        Assert.IsFalse(any.IsError,any.Message+any.Exception);Assert.IsTrue(any.Result);
        var all=await Timed("session-held-all",()=>precreated.ToCosmicAllAsync(row=>row.Name==name));
        Assert.IsFalse(all.IsError,all.Message+all.Exception);Assert.IsTrue(all.Result);
        Assert.AreEqual(1,await Timed("session-held-sync-count",()=>Task.FromResult(precreated.Count())));
        var expectedVersion=future.Result.Result.Result.Single().Version;
        var sum=await Timed("session-held-selected-sum",()=>precreated.Select(row=>row.Version).ToCosmicSumAsync());
        Assert.IsFalse(sum.IsError,sum.Message+sum.Exception);Assert.AreEqual(expectedVersion,sum.Result);
        Assert.AreEqual(expectedVersion,await Timed("session-held-selected-min",()=>Task.FromResult(precreated.Min(row=>row.Version))));
        var selected=await Timed("session-held-projection",()=>precreated.Select(row=>new{row.Name,row.Version}).ToCosmicListAsync());
        Assert.IsFalse(selected.IsError,selected.Message+selected.Exception);Assert.AreEqual(name,selected.Result.Single().Name);Assert.AreEqual(expectedVersion,selected.Result.Single().Version);
        var grouped=await Timed("session-held-group",()=>precreated.GroupBy(row=>row.Name).Select(group=>new{Key=group.Key,Count=group.Count()}).ToCosmicListAsync());
        Assert.IsFalse(grouped.IsError,grouped.Message+grouped.Exception);Assert.AreEqual(name,grouped.Result.Single().Key);Assert.AreEqual(1,grouped.Result.Single().Count);
        var firstEntity=await Timed("session-held-first",()=>precreated.AsCosmicTracking().ToCosmicFirstAsync());
        Assert.IsFalse(firstEntity.IsError,firstEntity.Message+firstEntity.Exception);Assert.AreSame(entity,firstEntity.Result);
        Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(entity,authority,out _));
        var united=await Timed("session-held-union",()=>precreated.Union(precreated).ToCosmicListAsync());
        Assert.IsFalse(united.IsError,united.Message+united.Exception);Assert.AreEqual(planned,united.Result.Single().Id);
        var joined=await Timed("session-held-join",()=>precreated.Join(precreated,left=>left.Id,right=>right.Id,(left,right)=>new{Left=left.Name,Right=right.Name}).ToCosmicListAsync());
        Assert.IsFalse(joined.IsError,joined.Message+joined.Exception);Assert.AreEqual(name,joined.Result.Single().Left);Assert.AreEqual(name,joined.Result.Single().Right);
        var composed=precreated.Where(row=>row.Name==name);
        var composedRows=await Timed("session-held-composed-rows",()=>composed.ToCosmicListAsync());
        Assert.IsFalse(composedRows.IsError,composedRows.Message+composedRows.Exception);Assert.AreEqual(planned,composedRows.Result.Single().Id);
        var composedNames=await Timed("session-held-composed-selection",()=>composed.Select(row=>row.Name).ToCosmicListAsync());
        Assert.IsFalse(composedNames.IsError,composedNames.Message+composedNames.Exception);Assert.AreEqual(name,composedNames.Result.Single());
        var composedCount=await Timed("session-held-composed-count",()=>composed.ToCosmicCountAsync());
        Assert.IsFalse(composedCount.IsError,composedCount.Message+composedCount.Exception);Assert.AreEqual(1,composedCount.Result);
        var setCount=await Timed("session-held-set-count",()=>precreated.Union(precreated).ToCosmicCountAsync());
        Assert.IsFalse(setCount.IsError,setCount.Message+setCount.Exception);Assert.AreEqual(1,setCount.Result);
        var setNames=await Timed("session-held-set-selection",()=>precreated.Union(precreated).Select(row=>row.Name).ToCosmicListAsync());
        Assert.IsFalse(setNames.IsError,setNames.Message+setNames.Exception);Assert.AreEqual(name,setNames.Result.Single());
        var selectedPipeline=rootQuery.Where(row=>row.Id==planned).Select(row=>new{row.Name,row.Version})
            .Where(row=>row.Version>=expectedVersion).OrderBy(row=>row.Name).Take(2);
        var selectedRows=await Timed("session-held-selected-pipeline",()=>selectedPipeline.ToCosmicListAsync());
        Assert.IsFalse(selectedRows.IsError,selectedRows.Message+selectedRows.Exception);Assert.AreEqual(name,selectedRows.Result.Single().Name);
        var selectedCount=await Timed("session-held-selected-count",()=>selectedPipeline.ToCosmicCountAsync());
        Assert.IsFalse(selectedCount.IsError,selectedCount.Message+selectedCount.Exception);Assert.AreEqual(1,selectedCount.Result);
        var selectedSum=await Timed("session-held-selected-pipeline-sum",()=>selectedPipeline.Select(row=>row.Version).ToCosmicSumAsync());
        Assert.IsFalse(selectedSum.IsError,selectedSum.Message+selectedSum.Exception);Assert.AreEqual(expectedVersion,selectedSum.Result);
        var selectedAll=await Timed("session-held-selected-all",()=>selectedPipeline.ToCosmicAllAsync(row=>row.Version==expectedVersion));
        Assert.IsFalse(selectedAll.IsError,selectedAll.Message+selectedAll.Exception);Assert.IsTrue(selectedAll.Result);
        var entitySelectedPipeline=precreated.Where(row=>row.Name==name).Select(row=>new{row.Name,row.Version})
            .Where(row=>row.Version>=expectedVersion).OrderBy(row=>row.Name).Take(2);
        var entitySelectedRows=await Timed("session-held-entity-selected-pipeline",()=>entitySelectedPipeline.ToCosmicListAsync());
        Assert.IsFalse(entitySelectedRows.IsError,entitySelectedRows.Message+entitySelectedRows.Exception);Assert.AreEqual(name,entitySelectedRows.Result.Single().Name);
        var entitySelectedCount=await Timed("session-held-entity-selected-count",()=>entitySelectedPipeline.ToCosmicCountAsync());
        Assert.IsFalse(entitySelectedCount.IsError,entitySelectedCount.Message+entitySelectedCount.Exception);Assert.AreEqual(1,entitySelectedCount.Result);
        var entitySelectedSum=await Timed("session-held-entity-selected-sum",()=>entitySelectedPipeline.Select(row=>row.Version).ToCosmicSumAsync());
        Assert.IsFalse(entitySelectedSum.IsError,entitySelectedSum.Message+entitySelectedSum.Exception);Assert.AreEqual(expectedVersion,entitySelectedSum.Result);
        var entitySelectedAll=await Timed("session-held-entity-selected-all",()=>entitySelectedPipeline.ToCosmicAllAsync(row=>row.Version==expectedVersion));
        Assert.IsFalse(entitySelectedAll.IsError,entitySelectedAll.Message+entitySelectedAll.Exception);Assert.IsTrue(entitySelectedAll.Result);
        var setSelectedRows=await Timed("session-held-set-selected-pipeline",()=>precreated.Union(precreated)
            .Select(row=>new{row.Name,row.Version}).Where(row=>row.Version>=expectedVersion).OrderBy(row=>row.Name).Take(2).ToCosmicListAsync());
        Assert.IsFalse(setSelectedRows.IsError,setSelectedRows.Message+setSelectedRows.Exception);Assert.AreEqual(name,setSelectedRows.Result.Single().Name);
        var projectedNames=precreated.Select(row=>new{row.Name,row.Version});
        var projectedUnion=projectedNames.Union(projectedNames);
        var projectedSetRows=await Timed("session-held-projected-set-rows",()=>projectedUnion.ToCosmicListAsync());
        Assert.IsFalse(projectedSetRows.IsError,projectedSetRows.Message+projectedSetRows.Exception);Assert.AreEqual(name,projectedSetRows.Result.Single().Name);
        var projectedSetCount=await Timed("session-held-projected-set-count",()=>projectedUnion.ToCosmicCountAsync());
        Assert.IsFalse(projectedSetCount.IsError,projectedSetCount.Message+projectedSetCount.Exception);Assert.AreEqual(1,projectedSetCount.Result);
        var projectedVersions=precreated.Select(row=>row.Version);
        var projectedSetSum=await Timed("session-held-projected-set-sum",()=>projectedVersions.Union(projectedVersions).ToCosmicSumAsync());
        Assert.IsFalse(projectedSetSum.IsError,projectedSetSum.Message+projectedSetSum.Exception);Assert.AreEqual(expectedVersion,projectedSetSum.Result);
        if (authority == ProviderType.SQLLiteDBOASIS)
        {
            var checkpoint = await session.CreateSavepointAsync();
            Assert.IsFalse(checkpoint.IsError, checkpoint.Message + checkpoint.Exception);
            entity.Name = "session-discarded-continuation";
            var transient = await session.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            Assert.IsFalse(transient.IsError, transient.Message + transient.Exception);
            Assert.AreEqual(2, session.TransactionOperationIds.Count);
            var rewound = await session.RollbackSavepointAsync(checkpoint.Result);
            Assert.IsFalse(rewound.IsError, rewound.Message + rewound.Exception);
            Assert.AreEqual(1, session.TransactionOperationIds.Count);
            Assert.AreEqual("session-discarded-continuation", entity.Name);
            var restored = await session.GetDatabaseValuesAsync(entity);
            Assert.IsFalse(restored.IsError, restored.Message + restored.Exception);
            Assert.AreEqual(name, restored.Result.Name);
            Assert.AreEqual(Guid.Empty, entity.Id);
            Assert.AreEqual(0, after);
        }
        entity.Name=name="session-second";
        var second=await Timed("session-second-flush",()=>session.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(second.IsError,second.Message+second.Exception);Assert.IsFalse(second.IsSaved);Assert.AreEqual(Guid.Empty,entity.Id);
        entity.Name="session-unflushed-edit";
        var committed=await Timed("session-commit",()=>session.CommitTransactionAsync());
        Assert.IsFalse(committed.IsError,committed.Message+committed.Exception);Assert.IsTrue(committed.IsSaved);Assert.AreEqual(planned,entity.Id);Assert.AreEqual(actor,entity.ParentHolonId);
        Assert.AreEqual("session-unflushed-edit",entity.Name);Assert.AreEqual(authority == ProviderType.SQLLiteDBOASIS ? 3 : 2,before);Assert.AreEqual(2,after);
        Assert.IsTrue(HolonChangeTracking.TryGetAcceptedRevision(entity,authority,out var accepted));
        var outside=await Timed("session-outside-committed",()=>Outside(planned));Assert.AreEqual("session-second",outside.Single().Name);
        Assert.AreEqual(CosmicConcurrency.GetProviderRevisionId(outside.Single(),authority),accepted);
        Assert.AreEqual(CosmicEntityState.Modified,session.State(entity).Result);
        await using var keyReader=CosmicSession.Create(manager,adapter,access).Result;
        Assert.IsFalse(keyReader.HasUniqueKey<Holon>(uniqueScope,row=>row.Name).IsError);
        var committedKey=await Timed("session-ordinary-unique-key",()=>keyReader.FindByKeyAsync<Holon>(uniqueScope,"session-second"));
        Assert.IsFalse(committedKey.IsError,committedKey.Message+committedKey.Exception);Assert.AreEqual(planned,committedKey.Result.Id);
        var rollbackBegin=await Timed("session-begin-rollback",()=>session.BeginTransactionAsync(new CosmicNativeTransactionOptions(64,128)));
        Assert.IsFalse(rollbackBegin.IsError,rollbackBegin.Message+rollbackBegin.Exception);Assert.IsFalse(session.SetFlushMode(CosmicFlushMode.Auto).IsError);
        var abandoned=new Holon{Id=Guid.Empty,Name="session-abandoned",IsActive=true,IsPublic=false};Assert.IsFalse(session.Add(abandoned).IsError);
        name=abandoned.Name;
        var abandonedRead=await Timed("session-auto-flush-read",()=>precreated.ToCosmicListAsync());
        Assert.IsFalse(abandonedRead.IsError,abandonedRead.Message+abandonedRead.Exception);var abandonedId=abandonedRead.Result.Single().Id;owned.Add(abandonedId);
        Assert.AreEqual(Guid.Empty,abandoned.Id);Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(abandoned,authority,out _));
        var rolled=await Timed("session-rollback",()=>session.RollbackTransactionAsync());Assert.IsFalse(rolled.IsError,rolled.Message+rolled.Exception);
        Assert.AreEqual(Guid.Empty,abandoned.Id);Assert.AreEqual("session-unflushed-edit",entity.Name);Assert.AreEqual(2,after);Assert.AreEqual(authority == ProviderType.SQLLiteDBOASIS ? 4 : 3,before);
        Assert.AreEqual("session-second",(await Timed("session-outside-rollback-existing",()=>Outside(planned))).Single().Name);
        Assert.AreEqual(0,(await Timed("session-outside-rollback-new",()=>Outside(abandonedId))).Count);
        await using var foreign=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result).Result;
        var attempt=HolonChangeTracking.Clone(entity);attempt.Name="session-forbidden";Assert.IsFalse(foreign.Update(attempt).IsError);
        Assert.IsFalse((await foreign.BeginTransactionAsync()).IsError);
        Assert.IsFalse(foreign.HasUniqueKey<Holon>(uniqueScope,row=>row.Name).IsError);
        var foreignKey=await Timed("session-foreign-unique-key",()=>foreign.FindByKeyAsync<Holon>(uniqueScope,"session-second"));
        Assert.IsFalse(foreignKey.IsError,foreignKey.Message+foreignKey.Exception);Assert.IsNull(foreignKey.Result);
        var denied=await Timed("session-foreign-refused",()=>foreign.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsTrue(denied.IsError);Assert.AreEqual("COSMIC_WRITE_FORBIDDEN",denied.ErrorCode,denied.Message+denied.Exception);
        Assert.IsFalse((await foreign.RollbackTransactionAsync()).IsError);
        await using var deleteSession=CosmicSession.Create(manager,adapter,access).Result;
        var deleteRoot=deleteSession.Linq<Holon>(CosmicQueryTrackingMode.NoTracking,16).Result;
        var deletedEntity=new Holon{Id=Guid.Empty,Name="session-staged-then-deleted",IsActive=true,IsPublic=false};
        Assert.IsFalse(deleteSession.Add(deletedEntity).IsError);
        Assert.IsFalse((await deleteSession.BeginTransactionAsync(new CosmicNativeTransactionOptions(64,128))).IsError);
        var beforeDeleteSave=await Timed("session-before-delete-save",()=>deleteSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(beforeDeleteSave.IsError,beforeDeleteSave.Message+beforeDeleteSave.Exception);Assert.AreEqual(Guid.Empty,deletedEntity.Id);
        var beforeDeleteRead=await Timed("session-before-delete-read",()=>deleteRoot.Where(row=>row.Name=="session-staged-then-deleted").ToCosmicListAsync());
        Assert.IsFalse(beforeDeleteRead.IsError,beforeDeleteRead.Message+beforeDeleteRead.Exception);var deletedId=beforeDeleteRead.Result.Single().Id;owned.Add(deletedId);
        Assert.IsFalse(deleteSession.Remove(deletedEntity).IsError);Assert.AreEqual(CosmicEntityState.Deleted,deleteSession.State(deletedEntity).Result);
        var deleteFlush=await Timed("session-staged-delete-flush",()=>deleteSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(deleteFlush.IsError,deleteFlush.Message+deleteFlush.Exception);Assert.IsFalse(deleteFlush.IsSaved);Assert.AreEqual(Guid.Empty,deletedEntity.Id);
        Assert.IsTrue(deletedEntity.IsActive);Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(deletedEntity,authority,out _));
        Assert.IsTrue(deleteSession.CancelRemoval(deletedEntity).IsError);
        var deleteCommit=await Timed("session-staged-delete-commit",()=>deleteSession.CommitTransactionAsync());
        Assert.IsFalse(deleteCommit.IsError,deleteCommit.Message+deleteCommit.Exception);Assert.IsTrue(deleteCommit.IsDeleted);
        Assert.AreEqual(deletedId,deletedEntity.Id);Assert.IsFalse(deletedEntity.IsActive);Assert.AreEqual(CosmicEntityState.Detached,deleteSession.State(deletedEntity).Result);
        var tombstones=await Timed("session-staged-delete-outside",()=>Outside(deletedId));
        Assert.AreEqual(1,tombstones.Count);Assert.IsFalse(tombstones.Single().IsActive);Assert.IsTrue(tombstones.Single().IsDeleted);
        await using var graphSession=CosmicSession.Create(manager,adapter,access).Result;
        var graphRoot=new Holon{Id=Guid.NewGuid(),Name="held-graph-root",IsActive=true,IsPublic=false};
        var graphChild=new Holon{Id=Guid.NewGuid(),ParentHolonId=graphRoot.Id,Name="held-graph-child",IsActive=true,IsPublic=false};
        owned.Add(graphRoot.Id);owned.Add(graphChild.Id);
        Assert.IsFalse(graphSession.Add(graphRoot).IsError);Assert.IsFalse(graphSession.Add(graphChild).IsError);
        var graphBegin=await Timed("session-graph-begin",()=>graphSession.BeginTransactionAsync(new CosmicNativeTransactionOptions(16,5)));
        Assert.IsFalse(graphBegin.IsError,graphBegin.Message+graphBegin.Exception);
        var graphWrite=await Timed("session-graph-stage",()=>graphSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(graphWrite.IsError,graphWrite.Message+graphWrite.Exception);Assert.IsFalse(graphWrite.IsSaved);
        var graphOptions=CosmicQueryGraphOptions.Create(recursive:false,maxChildDepth:1,maximumNodes:4,maximumPayloadBytes:1048576).Result;
        var graphQuery=graphSession.Query<Holon>().Result.Where(row=>row.Id==graphRoot.Id).Result.WithChildren(graphOptions).Result;
        var graphRows=await Timed("session-held-graph-read",()=>graphSession.ReadAsync(graphQuery,CosmicQueryTrackingMode.NoTracking,1));
        Assert.IsFalse(graphRows.IsError,graphRows.Message+graphRows.Exception);Assert.AreEqual(graphRoot.Id,graphRows.Result.Single().Id);
        Assert.AreEqual(graphChild.Id,graphRows.Result.Single().Children.Single().Id);Assert.AreEqual("held-graph-child",graphRows.Result.Single().Children.Single().Name);
        Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(graphRoot,authority,out _));Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(graphChild,authority,out _));
        var graphLimited=await Timed("session-held-graph-total-budget",()=>graphSession.ReadAsync(graphQuery,CosmicQueryTrackingMode.NoTracking,1));
        Assert.IsTrue(graphLimited.IsError);Assert.AreEqual("COSMIC_TRANSACTION_LIMIT",graphLimited.ErrorCode,graphLimited.Message+graphLimited.Exception);
        Assert.IsNull(graphLimited.Result);
        var graphRollback=await Timed("session-graph-rollback",()=>graphSession.RollbackTransactionAsync());
        Assert.IsFalse(graphRollback.IsError,graphRollback.Message+graphRollback.Exception);
        Assert.AreEqual(CosmicEntityState.Added,graphSession.State(graphRoot).Result);Assert.AreEqual(CosmicEntityState.Added,graphSession.State(graphChild).Result);
        Assert.AreEqual(0,(await Timed("session-graph-outside-root",()=>Outside(graphRoot.Id))).Count);
        Assert.AreEqual(0,(await Timed("session-graph-outside-child",()=>Outside(graphChild.Id))).Count);
        var versionedProvider=(IOASISDBStorageProvider)provider;var originalHistory=versionedProvider.IsVersionControlEnabled;
        versionedProvider.IsVersionControlEnabled=true;
        try
        {
            await using var temporalSession=CosmicSession.Create(manager,adapter,access).Result;
            var temporal=new Holon{Id=Guid.NewGuid(),Name="held-time-v1",IsActive=true,IsPublic=false};owned.Add(temporal.Id);
            Assert.IsFalse(temporalSession.Add(temporal).IsError);
            var timeCreated=await Timed("session-temporal-create",()=>temporalSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(timeCreated.IsError,timeCreated.Message+timeCreated.Exception);
            await Task.Delay(20);var betweenVersions=DateTime.UtcNow;await Task.Delay(20);
            temporal.Name="held-time-v2";
            var timeUpdated=await Timed("session-temporal-update",()=>temporalSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(timeUpdated.IsError,timeUpdated.Message+timeUpdated.Exception);
            Assert.IsTrue(HolonChangeTracking.TryGetAcceptedRevision(temporal,authority,out var timeRevision));
            temporal.Name="local-time-pending";
            var nativeTimeCurrent=await Timed("session-temporal-ordinary-current",()=>temporalSession.FindAsOfAsync<Holon>(temporal.Id,DateTime.UtcNow));
            Assert.IsFalse(nativeTimeCurrent.IsError,nativeTimeCurrent.Message+nativeTimeCurrent.Exception);Assert.AreEqual("held-time-v2",nativeTimeCurrent.Result.Name);Assert.AreNotSame(temporal,nativeTimeCurrent.Result);
            var timeBegin=await Timed("session-temporal-begin",()=>temporalSession.BeginTransactionAsync(new CosmicNativeTransactionOptions(32,64)));
            Assert.IsFalse(timeBegin.IsError,timeBegin.Message+timeBegin.Exception);temporal.Name="held-time-v3";
            var timeStaged=await Timed("session-temporal-stage",()=>temporalSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(timeStaged.IsError,timeStaged.Message+timeStaged.Exception);Assert.IsFalse(timeStaged.IsSaved);
            temporal.Name="local-time-unflushed";
            var historical=await Timed("session-temporal-asof-history",()=>temporalSession.FindAsOfAsync<Holon>(temporal.Id,betweenVersions));
            Assert.IsFalse(historical.IsError,historical.Message+historical.Exception);Assert.AreEqual("held-time-v1",historical.Result.Name);
            var privateTimeCurrent=await Timed("session-temporal-asof-current",()=>temporalSession.FindAsOfAsync<Holon>(temporal.Id,DateTime.UtcNow));
            Assert.IsFalse(privateTimeCurrent.IsError,privateTimeCurrent.Message+privateTimeCurrent.Exception);Assert.AreEqual("held-time-v3",privateTimeCurrent.Result.Name);
            var timeRollback=await Timed("session-temporal-rollback",()=>temporalSession.RollbackTransactionAsync());
            Assert.IsFalse(timeRollback.IsError,timeRollback.Message+timeRollback.Exception);
            Assert.AreEqual("local-time-unflushed",temporal.Name);Assert.AreEqual(CosmicEntityState.Modified,temporalSession.State(temporal).Result);
            Assert.IsTrue(HolonChangeTracking.TryGetAcceptedRevision(temporal,authority,out var timeAccepted));Assert.AreEqual(timeRevision,timeAccepted);
            await using var timeForeign=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result).Result;
            Assert.IsFalse((await timeForeign.BeginTransactionAsync()).IsError);
            var timeHidden=await Timed("session-temporal-foreign",()=>timeForeign.FindAsOfAsync<Holon>(temporal.Id,betweenVersions));
            Assert.IsFalse(timeHidden.IsError,timeHidden.Message+timeHidden.Exception);Assert.IsNull(timeHidden.Result);
            Assert.IsFalse((await timeForeign.RollbackTransactionAsync()).IsError);
            Assert.AreEqual("held-time-v2",(await Timed("session-temporal-outside",()=>Outside(temporal.Id))).Single().Name);
        }
        finally{versionedProvider.IsVersionControlEnabled=originalHistory;}
        var temporalModelBuilder=new CosmicModelBuilder();
        temporalModelBuilder.Entity<SplitProfileHolon>().SplitInto("profile",row=>row.Bio,row=>row.Age);
        temporalModelBuilder.Entity<XmlVersionHolon>();
        var temporalModel=temporalModelBuilder.Build();Assert.IsFalse(temporalModel.IsError,temporalModel.Message);
        await using var splitTimeSession=CosmicSession.Create(manager,adapter,access,temporalModel.Result).Result;
        var splitTime=await Timed("session-temporal-split-refusal",()=>splitTimeSession.FindAsOfAsync<SplitProfileHolon>(Guid.NewGuid(),DateTime.UtcNow));
        Assert.IsTrue(splitTime.IsError);Assert.AreEqual("COSMIC_AS_OF_SPLIT_UNSUPPORTED",splitTime.ErrorCode);
        var unrelatedTime=await Timed("session-temporal-unrelated-model",()=>splitTimeSession.FindAsOfAsync<XmlVersionHolon>(Guid.NewGuid(),DateTime.UtcNow));
        Assert.IsFalse(unrelatedTime.IsError,unrelatedTime.Message+unrelatedTime.Exception);Assert.IsNull(unrelatedTime.Result);
        var splitReadBuilder=new CosmicModelBuilder();
        splitReadBuilder.Entity<SplitProfileHolon>().SplitInto("profile",row=>row.Bio,row=>row.Age);
        var splitReadModel=splitReadBuilder.Build();Assert.IsFalse(splitReadModel.IsError,splitReadModel.Message);
        using var splitWriter=CosmicSession.Create(manager,adapter,access,splitReadModel.Result).Result;
        var splitProfile=new SplitProfileHolon{Id=Guid.NewGuid(),Name="detached-split",Bio="stored-bio",Age=41,IsActive=true,IsPublic=true};
        owned.Add(splitProfile.Id);owned.Add(splitReadModel.Result.SplitParts(typeof(SplitProfileHolon)).Single().PartId(splitProfile.Id));
        Assert.IsFalse(splitWriter.Add(splitProfile).IsError);
        var splitCreated=await Timed("session-split-create",()=>splitWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(splitCreated.IsError,splitCreated.Message+splitCreated.Exception);
        using var splitDetached=CosmicSession.Create(manager,adapter,access,splitReadModel.Result).Result;
        var detachedQuery=splitDetached.Query<SplitProfileHolon>().Result.Where(row=>row.Id==splitProfile.Id).Result;
        var detachedSplit=await Timed("session-split-detached-read",()=>splitDetached.ReadAsync(detachedQuery,CosmicQueryTrackingMode.NoTracking));
        Assert.IsFalse(detachedSplit.IsError,detachedSplit.Message+detachedSplit.Exception);Assert.AreEqual("stored-bio",detachedSplit.Result.Single().Bio);Assert.AreEqual(41,detachedSplit.Result.Single().Age);
        Assert.AreEqual(CosmicEntityState.Detached,splitDetached.State(detachedSplit.Result.Single()).Result);detachedSplit.Result.Single().Bio="detached-local";
        var detachedAgain=await Timed("session-split-detached-repeat",()=>splitDetached.ReadAsync(detachedQuery,CosmicQueryTrackingMode.NoTracking));
        Assert.IsFalse(detachedAgain.IsError,detachedAgain.Message+detachedAgain.Exception);Assert.AreEqual("stored-bio",detachedAgain.Result.Single().Bio);
        splitProfile.Bio="pending-bio";
        var trackedSplit=await Timed("session-split-pending-read",()=>splitWriter.ReadAsync(splitWriter.Query<SplitProfileHolon>().Result.Where(row=>row.Id==splitProfile.Id).Result));
        Assert.IsFalse(trackedSplit.IsError,trackedSplit.Message+trackedSplit.Exception);Assert.AreSame(splitProfile,trackedSplit.Result.Single());Assert.AreEqual("pending-bio",splitProfile.Bio);Assert.AreEqual(CosmicEntityState.Modified,splitWriter.State(splitProfile).Result);
        var splitUpdated=await Timed("session-split-update",()=>splitWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(splitUpdated.IsError,splitUpdated.Message+splitUpdated.Exception);Assert.IsTrue(splitUpdated.IsSaved);
        var splitWinner=await Timed("session-split-detached-winner",()=>splitDetached.ReadAsync(detachedQuery,CosmicQueryTrackingMode.NoTracking));
        Assert.IsFalse(splitWinner.IsError,splitWinner.Message+splitWinner.Exception);Assert.AreEqual("pending-bio",splitWinner.Result.Single().Bio);
        using var publicSplitReader=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,splitReadModel.Result).Result;
        var publicSplitQuery=publicSplitReader.Query<SplitProfileHolon>().Result.Where(row=>row.Id==splitProfile.Id).Result;
        var publicSplitRead=await Timed("session-split-public-cache",()=>publicSplitReader.ReadAsync(publicSplitQuery));
        Assert.IsFalse(publicSplitRead.IsError,publicSplitRead.Message+publicSplitRead.Exception);Assert.AreEqual("pending-bio",publicSplitRead.Result.Single().Bio);
        using var partOwner=CosmicSession.Create(manager,adapter,access).Result;
        var profilePartId=splitReadModel.Result.SplitParts(typeof(SplitProfileHolon)).Single().PartId(splitProfile.Id);
        var ownedPart=await Timed("session-split-part-owner-read",()=>partOwner.ReadAsync(partOwner.Query<Holon>().Result.Where(row=>row.Id==profilePartId).Result.Take(1).Result,maximumResults:1));
        Assert.IsFalse(ownedPart.IsError,ownedPart.Message+ownedPart.Exception);var privatePart=ownedPart.Result.Single();privatePart.IsPublic=false;
        var partPrivacy=await Timed("session-split-part-private",()=>partOwner.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(partPrivacy.IsError,partPrivacy.Message+partPrivacy.Exception);Assert.IsTrue(partPrivacy.IsSaved);
        var revokedPart=await Timed("session-split-public-recheck",()=>publicSplitReader.ReadAsync(publicSplitQuery));
        Assert.IsTrue(revokedPart.IsError);Assert.AreEqual("COSMIC_SPLIT_PART_MISSING",revokedPart.ErrorCode);
        var syncSplitQuery=splitDetached.Linq<SplitProfileHolon>(CosmicQueryTrackingMode.NoTracking).Result.Where(row=>row.Id==splitProfile.Id);
        var syncSplitError=Assert.ThrowsException<CosmicLinqException>(()=>syncSplitQuery.Single());
        Assert.AreEqual("COSMIC_SPLIT_REQUIRES_ASYNC",syncSplitError.Code);
        var syncScalar=syncSplitQuery.Select(row=>row.Name).Single();Assert.AreEqual("detached-split",syncScalar);
        await using var splitHeld=CosmicSession.Create(manager,adapter,access,splitReadModel.Result).Result;
        var heldProfile=new SplitProfileHolon{Id=Guid.NewGuid(),Name="held-split",Bio="split-first",Age=31,IsActive=true,IsPublic=false};
        owned.Add(heldProfile.Id);owned.Add(splitReadModel.Result.SplitParts(typeof(SplitProfileHolon)).Single().PartId(heldProfile.Id));
        Assert.IsFalse(splitHeld.Add(heldProfile).IsError);
        Assert.IsFalse((await Timed("session-split-held-begin",()=>splitHeld.BeginTransactionAsync(new CosmicNativeTransactionOptions(16,64)))).IsError);
        var heldProfileFirst=await Timed("session-split-held-first",()=>splitHeld.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(heldProfileFirst.IsError,heldProfileFirst.Message+heldProfileFirst.Exception);Assert.IsFalse(heldProfileFirst.IsSaved);
        var heldProfileQuery=splitHeld.Query<SplitProfileHolon>().Result.Where(row=>row.Id==heldProfile.Id).Result.Take(2).Result;
        var heldProfileRead=await Timed("session-split-held-detached",()=>splitHeld.ReadAsync(heldProfileQuery,CosmicQueryTrackingMode.NoTracking,maximumResults:2));
        Assert.IsFalse(heldProfileRead.IsError,heldProfileRead.Message+heldProfileRead.Exception);Assert.AreEqual("split-first",heldProfileRead.Result.Single().Bio);Assert.AreEqual(31,heldProfileRead.Result.Single().Age);
        var heldProfileTracked=await Timed("session-split-held-tracked",()=>splitHeld.ReadAsync(heldProfileQuery,maximumResults:2));
        Assert.IsFalse(heldProfileTracked.IsError,heldProfileTracked.Message+heldProfileTracked.Exception);Assert.AreSame(heldProfile,heldProfileTracked.Result.Single());
        Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(heldProfile,authority,out _));
        heldProfile.Bio="split-second";heldProfile.Age=32;
        var heldProfileSecond=await Timed("session-split-held-second",()=>splitHeld.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(heldProfileSecond.IsError,heldProfileSecond.Message+heldProfileSecond.Exception);Assert.IsFalse(heldProfileSecond.IsSaved);
        heldProfile.Bio="split-after-flush";
        var heldProfileCommit=await Timed("session-split-held-commit",()=>splitHeld.CommitTransactionAsync());
        Assert.IsFalse(heldProfileCommit.IsError,heldProfileCommit.Message+heldProfileCommit.Exception);Assert.IsTrue(heldProfileCommit.IsSaved);
        Assert.AreEqual("split-after-flush",heldProfile.Bio);Assert.AreEqual(CosmicEntityState.Modified,splitHeld.State(heldProfile).Result);
        Assert.IsTrue(HolonChangeTracking.TryGetAcceptedRevision(heldProfile,authority,out _));
        var heldProfileOutside=await Timed("session-split-held-outside",()=>splitDetached.ReadAsync(splitDetached.Query<SplitProfileHolon>().Result.Where(row=>row.Id==heldProfile.Id).Result,CosmicQueryTrackingMode.NoTracking));
        Assert.IsFalse(heldProfileOutside.IsError,heldProfileOutside.Message+heldProfileOutside.Exception);Assert.AreEqual("split-second",heldProfileOutside.Result.Single().Bio);Assert.AreEqual(32,heldProfileOutside.Result.Single().Age);
        await using var splitAbort=CosmicSession.Create(manager,adapter,access,splitReadModel.Result).Result;
        var abortProfile=new SplitProfileHolon{Id=Guid.NewGuid(),Name="aborted-split",Bio="abort-first",Age=19,IsActive=true,IsPublic=false};
        owned.Add(abortProfile.Id);owned.Add(splitReadModel.Result.SplitParts(typeof(SplitProfileHolon)).Single().PartId(abortProfile.Id));
        Assert.IsFalse(splitAbort.Add(abortProfile).IsError);
        Assert.IsFalse((await Timed("session-split-abort-begin",()=>splitAbort.BeginTransactionAsync())).IsError);
        var abortProfileCreate=await Timed("session-split-abort-create",()=>splitAbort.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(abortProfileCreate.IsError,abortProfileCreate.Message+abortProfileCreate.Exception);Assert.IsFalse(abortProfileCreate.IsSaved);
        abortProfile.Bio="abort-local";Assert.IsFalse(splitAbort.Remove(abortProfile).IsError);
        var abortReload=await Timed("session-split-staged-reload",()=>splitAbort.ReloadAsync(abortProfile));
        Assert.IsFalse(abortReload.IsError,abortReload.Message+abortReload.Exception);Assert.AreSame(abortProfile,abortReload.Result);Assert.AreEqual("abort-first",abortProfile.Bio);Assert.AreEqual(CosmicEntityState.Added,splitAbort.State(abortProfile).Result);Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(abortProfile,authority,out _));
        Assert.IsFalse(splitAbort.Remove(abortProfile).IsError);
        var abortProfileDelete=await Timed("session-split-abort-delete",()=>splitAbort.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(abortProfileDelete.IsError,abortProfileDelete.Message+abortProfileDelete.Exception);Assert.IsFalse(abortProfileDelete.IsSaved);
        var abortProfileRollback=await Timed("session-split-abort-rollback",()=>splitAbort.RollbackTransactionAsync());
        Assert.IsFalse(abortProfileRollback.IsError,abortProfileRollback.Message+abortProfileRollback.Exception);Assert.AreEqual("abort-first",abortProfile.Bio);Assert.AreEqual(CosmicEntityState.Deleted,splitAbort.State(abortProfile).Result);
        Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(abortProfile,authority,out _));
        var abortProfileOutside=await Timed("session-split-abort-outside",()=>splitDetached.ReadAsync(splitDetached.Query<SplitProfileHolon>().Result.Where(row=>row.Id==abortProfile.Id).Result,CosmicQueryTrackingMode.NoTracking));
        Assert.IsFalse(abortProfileOutside.IsError,abortProfileOutside.Message+abortProfileOutside.Exception);Assert.AreEqual(0,abortProfileOutside.Result.Count);
        await using var generatedParents=CosmicSession.Create(manager,adapter,access).Result;
        var generatedParent=new Holon{Id=Guid.Empty,Name="parent-"+actor.ToString("N"),IsActive=true,IsPublic=false};
        var generatedChild=new Holon{Id=Guid.Empty,Name="child-"+actor.ToString("N"),ParentHolon=generatedParent,IsActive=true,IsPublic=false};
        Assert.IsFalse(generatedParents.Add(generatedChild).IsError);Assert.IsFalse(generatedParents.Add(generatedParent).IsError);
        Assert.IsFalse((await Timed("session-generated-parent-begin",()=>generatedParents.BeginTransactionAsync(new CosmicNativeTransactionOptions(16,128)))).IsError);
        var generatedFirst=await Timed("session-generated-parent-first",()=>generatedParents.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(generatedFirst.IsError,generatedFirst.Message+generatedFirst.Exception);Assert.IsFalse(generatedFirst.IsSaved);Assert.AreEqual(Guid.Empty,generatedParent.Id);Assert.AreEqual(Guid.Empty,generatedChild.Id);
        var generatedChildName=generatedChild.Name;
        var generatedRead=await Timed("session-generated-parent-private",()=>generatedParents.ReadAsync(generatedParents.Query<Holon>().Result.Where(row=>row.Name==generatedChildName).Result.Take(2).Result,CosmicQueryTrackingMode.NoTracking));
        Assert.IsFalse(generatedRead.IsError,generatedRead.Message+generatedRead.Exception);var generatedChildId=generatedRead.Result.Single().Id;var generatedParentId=generatedRead.Result.Single().ParentHolonId;
        owned.Add(generatedChildId);owned.Add(generatedParentId);Assert.AreNotEqual(Guid.Empty,generatedParentId);Assert.AreEqual(Guid.Empty,generatedParent.Id);
        var lateChild=new Holon{Id=Guid.Empty,Name="late-child-"+actor.ToString("N"),ParentHolon=generatedParent,IsActive=true,IsPublic=false};Assert.IsFalse(generatedParents.Add(lateChild).IsError);
        var generatedSecond=await Timed("session-generated-parent-second",()=>generatedParents.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(generatedSecond.IsError,generatedSecond.Message+generatedSecond.Exception);Assert.IsFalse(generatedSecond.IsSaved);
        var lateName=lateChild.Name;var lateRead=await Timed("session-generated-parent-late",()=>generatedParents.ReadAsync(generatedParents.Query<Holon>().Result.Where(row=>row.Name==lateName).Result.Take(2).Result,CosmicQueryTrackingMode.NoTracking));
        Assert.IsFalse(lateRead.IsError,lateRead.Message+lateRead.Exception);owned.Add(lateRead.Result.Single().Id);Assert.AreEqual(generatedParentId,lateRead.Result.Single().ParentHolonId);Assert.AreEqual(Guid.Empty,generatedParent.Id);Assert.AreEqual(Guid.Empty,lateChild.Id);
        var generatedCommit=await Timed("session-generated-parent-commit",()=>generatedParents.CommitTransactionAsync());
        Assert.IsFalse(generatedCommit.IsError,generatedCommit.Message+generatedCommit.Exception);Assert.IsTrue(generatedCommit.IsSaved);Assert.AreEqual(generatedParentId,generatedParent.Id);Assert.AreEqual(generatedChildId,generatedChild.Id);
        Assert.AreSame(generatedParent,generatedChild.ParentHolon);Assert.AreSame(generatedParent,lateChild.ParentHolon);Assert.AreEqual(generatedParent.Id,generatedChild.ParentHolonId);Assert.AreEqual(generatedParent.Id,lateChild.ParentHolonId);
        Assert.IsTrue(HolonChangeTracking.TryGetAcceptedRevision(generatedChild,authority,out _));Assert.IsTrue(HolonChangeTracking.TryGetAcceptedRevision(lateChild,authority,out _));
        Assert.AreEqual(generatedParent.Id,(await Timed("session-generated-parent-outside",()=>Outside(generatedChild.Id))).Single().ParentHolonId);
        await using var parentAbort=CosmicSession.Create(manager,adapter,access).Result;
        var abortParent=new Holon{Id=Guid.Empty,Name="abort-parent-"+actor.ToString("N"),IsActive=true,IsPublic=false};
        var abortChild=new Holon{Id=Guid.Empty,Name="abort-child-"+actor.ToString("N"),ParentHolon=abortParent,IsActive=true,IsPublic=false};
        Assert.IsFalse(parentAbort.Add(abortChild).IsError);Assert.IsFalse(parentAbort.Add(abortParent).IsError);
        Assert.IsFalse((await Timed("session-generated-parent-abort-begin",()=>parentAbort.BeginTransactionAsync(new CosmicNativeTransactionOptions(16,128)))).IsError);
        var parentAbortStage=await Timed("session-generated-parent-abort-stage",()=>parentAbort.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(parentAbortStage.IsError,parentAbortStage.Message+parentAbortStage.Exception);
        var abortChildName=abortChild.Name;var parentAbortRead=await Timed("session-generated-parent-abort-private",()=>parentAbort.ReadAsync(parentAbort.Query<Holon>().Result.Where(row=>row.Name==abortChildName).Result.Take(2).Result,CosmicQueryTrackingMode.NoTracking));
        Assert.IsFalse(parentAbortRead.IsError,parentAbortRead.Message+parentAbortRead.Exception);var abortChildId=parentAbortRead.Result.Single().Id;owned.Add(abortChildId);owned.Add(parentAbortRead.Result.Single().ParentHolonId);
        Assert.IsFalse((await Timed("session-generated-parent-abort",()=>parentAbort.RollbackTransactionAsync())).IsError);Assert.AreEqual(Guid.Empty,abortChild.Id);Assert.AreEqual(Guid.Empty,abortParent.Id);Assert.AreEqual(Guid.Empty,abortChild.ParentHolonId);Assert.AreSame(abortParent,abortChild.ParentHolon);Assert.IsFalse(HolonChangeTracking.TryGetAcceptedRevision(abortChild,authority,out _));
        Assert.AreEqual(0,(await Timed("session-generated-parent-abort-outside",()=>Outside(abortChildId))).Count);
        using var referenceCycleSession=CosmicSession.Create(manager,adapter,access).Result;
        var cycleA=new Holon{Id=Guid.Empty,Name="cycle-a",IsActive=true};var cycleB=new Holon{Id=Guid.Empty,Name="cycle-b",IsActive=true};cycleA.ParentHolon=cycleB;cycleB.ParentHolon=cycleA;
        Assert.IsFalse(referenceCycleSession.Add(cycleA).IsError);Assert.IsFalse(referenceCycleSession.Add(cycleB).IsError);
        var refusedCycle=await Timed("session-generated-parent-ref-cycle",()=>referenceCycleSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsTrue(refusedCycle.IsError);Assert.AreEqual("COSMIC_PARENT_CYCLE",refusedCycle.ErrorCode);
        using var mixedCycleSession=CosmicSession.Create(manager,adapter,access).Result;
        var mixedA=new Holon{Id=Guid.NewGuid(),Name="mixed-cycle-a",IsActive=true};var mixedB=new Holon{Id=Guid.Empty,Name="mixed-cycle-b",ParentHolonId=mixedA.Id,IsActive=true};mixedA.ParentHolon=mixedB;owned.Add(mixedA.Id);
        Assert.IsFalse(mixedCycleSession.Add(mixedA).IsError);Assert.IsFalse(mixedCycleSession.Add(mixedB).IsError);
        var refusedMixed=await Timed("session-generated-parent-mixed-cycle",()=>mixedCycleSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsTrue(refusedMixed.IsError);Assert.AreEqual("COSMIC_PARENT_CYCLE",refusedMixed.ErrorCode);Assert.AreEqual(Guid.Empty,mixedB.Id);
        using var conflictingParentSession=CosmicSession.Create(manager,adapter,access).Result;
        var conflictingChild=new Holon{Id=Guid.Empty,Name="conflicting-parent",ParentHolon=generatedParent,ParentHolonId=Guid.NewGuid(),IsActive=true};Assert.IsFalse(conflictingParentSession.Add(conflictingChild).IsError);
        var refusedParent=await Timed("session-generated-parent-conflict",()=>conflictingParentSession.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsTrue(refusedParent.IsError);Assert.AreEqual(Guid.Empty,conflictingChild.Id);
        var plainBuilder=new CosmicPocoModelBuilder<HeldPlainRecord>("O03_poco_"+actor.ToString("N"));plainBuilder.HasKey(row=>row.Id);plainBuilder.Property(row=>row.Name);plainBuilder.Property(row=>row.Score);
        var plainModel=plainBuilder.Build();Assert.IsFalse(plainModel.IsError,plainModel.Message+plainModel.Exception);
        await using var plainHeld=CosmicPocoContext<HeldPlainRecord>.Create(manager,adapter,access,plainModel.Result).Result;
        var plainEntity=new HeldPlainRecord{Name="plain-first",Score=10};Assert.IsFalse(plainHeld.Add(plainEntity).IsError);var plainId=plainHeld.Identity(plainEntity).Result;owned.Add(plainId);
        var plainFuture=plainHeld.Linq(16,CosmicQueryTrackingMode.NoTracking).Result.Where(row=>row.Name=="plain-first").Take(2);
        Assert.IsFalse((await Timed("session-poco-begin",()=>plainHeld.BeginTransactionAsync(new CosmicNativeTransactionOptions(16,128)))).IsError);
        var plainFirst=await Timed("session-poco-first",()=>plainHeld.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(plainFirst.IsError,plainFirst.Message+plainFirst.Exception);Assert.IsFalse(plainFirst.IsSaved);Assert.AreEqual(Guid.Empty,plainEntity.Id);
        var plainPrivate=await Timed("session-poco-private",()=>plainFuture.ToCosmicSingleAsync());
        Assert.IsFalse(plainPrivate.IsError,plainPrivate.Message+plainPrivate.Exception);Assert.AreEqual(plainId,plainPrivate.Result.Id);Assert.AreEqual(10,plainPrivate.Result.Score);Assert.AreEqual(Guid.Empty,plainEntity.Id);
        var plainCount=await Timed("session-poco-count",()=>plainFuture.ToCosmicCountAsync());Assert.IsFalse(plainCount.IsError,plainCount.Message+plainCount.Exception);Assert.AreEqual(1,plainCount.Result);
        var plainTracked=await Timed("session-poco-tracked",()=>plainHeld.Linq(16).Result.Where(row=>row.Id==plainId).ToCosmicSingleAsync());
        Assert.IsFalse(plainTracked.IsError,plainTracked.Message+plainTracked.Exception);Assert.AreSame(plainEntity,plainTracked.Result);Assert.AreEqual(Guid.Empty,plainEntity.Id);
        using var plainOutside=CosmicPocoContext<HeldPlainRecord>.Create(manager,adapter,access,plainModel.Result).Result;
        var plainHidden=await Timed("session-poco-hidden",()=>plainOutside.Linq().Result.Where(row=>row.Id==plainId).ToCosmicListAsync());Assert.IsFalse(plainHidden.IsError,plainHidden.Message+plainHidden.Exception);Assert.AreEqual(0,plainHidden.Result.Count);
        plainEntity.Name="plain-second";plainEntity.Score=20;
        var plainSecond=await Timed("session-poco-second",()=>plainHeld.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(plainSecond.IsError,plainSecond.Message+plainSecond.Exception);Assert.IsFalse(plainSecond.IsSaved);
        var plainNoop=await Timed("session-poco-noop",()=>plainHeld.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(plainNoop.IsError,plainNoop.Message+plainNoop.Exception);Assert.IsFalse(plainNoop.IsSaved);Assert.AreEqual(2,plainHeld.TransactionOperationIds.Count);
        if (authority == ProviderType.SQLLiteDBOASIS)
        {
            var checkpoint = await plainHeld.CreateSavepointAsync();
            Assert.IsFalse(checkpoint.IsError, checkpoint.Message + checkpoint.Exception);
            Assert.IsFalse(plainHeld.Remove(plainEntity).IsError);
            var discardedDelete = await plainHeld.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            Assert.IsFalse(discardedDelete.IsError, discardedDelete.Message + discardedDelete.Exception);
            Assert.AreEqual(3, plainHeld.TransactionOperationIds.Count);
            var rolledBack = await plainHeld.RollbackSavepointAsync(checkpoint.Result);
            Assert.IsFalse(rolledBack.IsError, rolledBack.Message + rolledBack.Exception);
            Assert.AreEqual(2, plainHeld.TransactionOperationIds.Count);
            Assert.AreEqual(Guid.Empty, plainEntity.Id);
        }
        plainEntity.Score=99;
        var plainCommit=await Timed("session-poco-commit",()=>plainHeld.CommitTransactionAsync());Assert.IsFalse(plainCommit.IsError,plainCommit.Message+plainCommit.Exception);Assert.IsTrue(plainCommit.IsSaved);Assert.IsFalse(plainCommit.IsDeleted);Assert.AreEqual(1,plainCommit.SavedCount);Assert.AreEqual(plainId,plainHeld.Identity(plainEntity).Result);Assert.AreEqual(plainId,plainEntity.Id);Assert.AreEqual(99,plainEntity.Score);
        var plainWinner=await Timed("session-poco-outside",()=>plainOutside.Linq(trackingMode:CosmicQueryTrackingMode.NoTracking).Result.Where(row=>row.Id==plainId).ToCosmicSingleAsync());Assert.IsFalse(plainWinner.IsError,plainWinner.Message+plainWinner.Exception);Assert.AreEqual("plain-second",plainWinner.Result.Name);Assert.AreEqual(20,plainWinner.Result.Score);
        Assert.IsFalse((await Timed("session-poco-delete-begin",()=>plainHeld.BeginTransactionAsync())).IsError);Assert.IsFalse(plainHeld.Remove(plainEntity).IsError);
        var plainDelete=await Timed("session-poco-delete-stage",()=>plainHeld.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(plainDelete.IsError,plainDelete.Message+plainDelete.Exception);Assert.IsFalse(plainDelete.IsSaved);
        var plainDeleted=await Timed("session-poco-delete-commit",()=>plainHeld.CommitTransactionAsync());Assert.IsFalse(plainDeleted.IsError,plainDeleted.Message+plainDeleted.Exception);Assert.IsTrue(plainDeleted.IsSaved);Assert.IsTrue(plainDeleted.IsDeleted);Assert.AreEqual(0,plainDeleted.SavedCount);Assert.AreEqual(1,plainDeleted.DeletedCount);Assert.IsTrue(plainHeld.Identity(plainEntity).IsError);
        var plainTombstone=await Timed("session-poco-delete-outside",()=>Outside(plainId));Assert.AreEqual(1,plainTombstone.Count);Assert.IsTrue(plainTombstone.Single().IsDeleted);Assert.IsFalse(plainTombstone.Single().IsActive);
        await using var plainAbort=CosmicPocoContext<HeldPlainRecord>.Create(manager,adapter,access,plainModel.Result).Result;
        var plainAborted=new HeldPlainRecord{Name="plain-abort",Score=1};Assert.IsFalse(plainAbort.Add(plainAborted).IsError);var plainAbortId=plainAbort.Identity(plainAborted).Result;owned.Add(plainAbortId);
        Assert.IsFalse((await Timed("session-poco-abort-begin",()=>plainAbort.BeginTransactionAsync())).IsError);
        var plainAbortFirst=await Timed("session-poco-abort-first",()=>plainAbort.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(plainAbortFirst.IsError,plainAbortFirst.Message+plainAbortFirst.Exception);
        plainAborted.Score=2;var plainAbortSecond=await Timed("session-poco-abort-second",()=>plainAbort.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(plainAbortSecond.IsError,plainAbortSecond.Message+plainAbortSecond.Exception);
        Assert.IsFalse((await Timed("session-poco-abort",()=>plainAbort.RollbackTransactionAsync())).IsError);Assert.AreEqual(Guid.Empty,plainAborted.Id);Assert.AreEqual(2,plainAborted.Score);
        var plainAbortHidden=await Timed("session-poco-abort-outside",()=>plainOutside.Linq().Result.Where(row=>row.Id==plainAbortId).ToCosmicListAsync());Assert.IsFalse(plainAbortHidden.IsError,plainAbortHidden.Message+plainAbortHidden.Exception);Assert.AreEqual(0,plainAbortHidden.Result.Count);
        var plainRecovered=await Timed("session-poco-recovery-save",()=>plainAbort.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(plainRecovered.IsError,plainRecovered.Message+plainRecovered.Exception);Assert.IsTrue(plainRecovered.IsSaved);Assert.AreEqual(plainAbortId,plainAborted.Id);
        var plainRecoveryRead=await Timed("session-poco-recovery-outside",()=>plainOutside.Linq(trackingMode:CosmicQueryTrackingMode.NoTracking).Result.Where(row=>row.Id==plainAbortId).ToCosmicSingleAsync());Assert.IsFalse(plainRecoveryRead.IsError,plainRecoveryRead.Message+plainRecoveryRead.Exception);Assert.AreEqual(2,plainRecoveryRead.Result.Score);
        var plainDisposed=new HeldPlainRecord{Name="plain-dispose",Score=3};Guid plainDisposedId;
        await using(var plainDisposal=CosmicPocoContext<HeldPlainRecord>.Create(manager,adapter,access,plainModel.Result).Result)
        {
            Assert.IsFalse(plainDisposal.Add(plainDisposed).IsError);plainDisposedId=plainDisposal.Identity(plainDisposed).Result;owned.Add(plainDisposedId);
            Assert.IsFalse((await Timed("session-poco-dispose-begin",()=>plainDisposal.BeginTransactionAsync())).IsError);
            var plainDisposeStage=await Timed("session-poco-dispose-stage",()=>plainDisposal.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(plainDisposeStage.IsError,plainDisposeStage.Message+plainDisposeStage.Exception);
        }
        Assert.AreEqual(Guid.Empty,plainDisposed.Id);
        var plainDisposeRead=await Timed("session-poco-dispose-outside",()=>plainOutside.Linq().Result.Where(row=>row.Id==plainDisposedId).ToCosmicListAsync());Assert.IsFalse(plainDisposeRead.IsError,plainDisposeRead.Message+plainDisposeRead.Exception);Assert.AreEqual(0,plainDisposeRead.Result.Count);
        await using var explicitStateless=CosmicStatelessSession.Create(manager,adapter,access).Result;
        var statelessName="stateless-first-"+actor.ToString("N");
        var statelessFuture=explicitStateless.Linq<Holon>(16).Result.Where(row=>row.Name==statelessName).Take(2);
        var statelessInput=new Holon{Id=Guid.Empty,Name=statelessName,Description="stored-stateless",IsActive=true,IsPublic=false,IsNewHolon=true};
        Assert.IsFalse((await Timed("session-stateless-begin",()=>explicitStateless.BeginTransactionAsync(new CosmicNativeTransactionOptions(32,256)))).IsError);
        if (authority == ProviderType.SQLLiteDBOASIS)
        {
            var checkpoint = await explicitStateless.CreateSavepointAsync();
            Assert.IsFalse(checkpoint.IsError, checkpoint.Message + checkpoint.Exception);
            var discarded = await explicitStateless.InsertAsync(new[]{statelessInput}, new CosmicWriteOptions(Guid.NewGuid()));
            Assert.IsFalse(discarded.IsError, discarded.Message + discarded.Exception);
            Assert.AreEqual(1, explicitStateless.TransactionOperationIds.Count);
            Assert.IsFalse(discarded.IsSaved);
            var rewound = await explicitStateless.RollbackSavepointAsync(checkpoint.Result);
            Assert.IsFalse(rewound.IsError, rewound.Message + rewound.Exception);
            Assert.AreEqual(0, explicitStateless.TransactionOperationIds.Count);
            Assert.AreEqual(Guid.Empty, statelessInput.Id);
            var absent = await statelessFuture.ToCosmicListAsync();
            Assert.IsFalse(absent.IsError, absent.Message + absent.Exception);
            Assert.AreEqual(0, absent.Result.Count);
            // The next insert must accept this same source under a fresh operation ID.
        }
        var statelessInsert=await Timed("session-stateless-insert",()=>explicitStateless.InsertAsync(new[]{statelessInput},new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(statelessInsert.IsError,statelessInsert.Message+statelessInsert.Exception);Assert.IsFalse(statelessInsert.IsSaved);Assert.AreEqual(Guid.Empty,statelessInput.Id);
        var reusedSource=await Timed("session-stateless-source-lease",()=>explicitStateless.InsertAsync(new[]{statelessInput},new CosmicWriteOptions(Guid.NewGuid())));Assert.IsTrue(reusedSource.IsError);Assert.AreEqual("COSMIC_TRANSACTION_SOURCE_BUSY",reusedSource.ErrorCode);Assert.AreEqual(1,explicitStateless.TransactionOperationIds.Count);
        statelessInput.Description="local-stateless";
        var statelessPrivate=await Timed("session-stateless-private",()=>statelessFuture.ToCosmicListAsync());Assert.IsFalse(statelessPrivate.IsError,statelessPrivate.Message+statelessPrivate.Exception);var statelessId=statelessPrivate.Result.Single().Id;owned.Add(statelessId);Assert.AreEqual("stored-stateless",statelessPrivate.Result.Single().Description);
        var statelessAgain=await Timed("session-stateless-fresh",()=>statelessFuture.ToCosmicListAsync());Assert.IsFalse(statelessAgain.IsError,statelessAgain.Message+statelessAgain.Exception);Assert.AreNotSame(statelessPrivate.Result.Single(),statelessAgain.Result.Single());
        Assert.AreEqual(1,await Timed("session-stateless-count",()=>Task.FromResult(statelessFuture.Count())));
        var statelessGet=await Timed("session-stateless-get",()=>explicitStateless.GetAsync<Holon>(statelessId));Assert.IsFalse(statelessGet.IsError,statelessGet.Message+statelessGet.Exception);Assert.AreNotSame(statelessAgain.Result.Single(),statelessGet.Result);
        var statelessVersion=CosmicConcurrency.GetProviderRevisionId(statelessGet.Result,authority);Assert.IsTrue(statelessVersion.HasValue);statelessGet.Result.Name="stateless-updated";
        var statelessUpdate=await Timed("session-stateless-update",()=>explicitStateless.SaveAsync(new[]{statelessGet.Result},new CosmicWriteOptions(Guid.NewGuid(),new Dictionary<Guid,Guid?>{{statelessId,statelessVersion}})));Assert.IsFalse(statelessUpdate.IsError,statelessUpdate.Message+statelessUpdate.Exception);Assert.IsFalse(statelessUpdate.IsSaved);
        var statelessSetQuery=explicitStateless.Query<Holon>().Result.Where(row=>row.Id==statelessId).Result.Take(1).Result;
        var statelessSet=await Timed("session-stateless-set-update",()=>explicitStateless.ExecuteUpdateAsync(statelessSetQuery,row=>row.Description="stateless-set",new CosmicWriteOptions(Guid.NewGuid()),maximumRows:2));Assert.IsFalse(statelessSet.IsError,statelessSet.Message+statelessSet.Exception);Assert.AreEqual(1,statelessSet.Result);Assert.IsFalse(statelessSet.IsSaved);
        Holon statelessCopy=null;var copiedName="stateless-copy-"+actor.ToString("N");
        var statelessCopyResult=await Timed("session-stateless-insert-select",()=>explicitStateless.InsertFromQueryAsync<Holon,Holon>(statelessSetQuery,row=>statelessCopy=new Holon{Name=copiedName,Description=row.Description,IsActive=true,IsPublic=false},new CosmicWriteOptions(Guid.NewGuid()),maximumRows:2));Assert.IsFalse(statelessCopyResult.IsError,statelessCopyResult.Message+statelessCopyResult.Exception);Assert.AreEqual(1,statelessCopyResult.Result);Assert.IsFalse(statelessCopyResult.IsSaved);Assert.AreEqual(Guid.Empty,statelessCopy.Id);
        var privateCopy=await Timed("session-stateless-copy-private",()=>explicitStateless.ReadAsync(explicitStateless.Query<Holon>().Result.Where(row=>row.Name==copiedName).Result.Take(2).Result,maximumResults:2));Assert.IsFalse(privateCopy.IsError,privateCopy.Message+privateCopy.Exception);var copyId=privateCopy.Result.Single().Id;owned.Add(copyId);
        var statelessDelete=await Timed("session-stateless-set-delete",()=>explicitStateless.ExecuteDeleteAsync(explicitStateless.Query<Holon>().Result.Where(row=>row.Id==copyId).Result.Take(1).Result,new CosmicWriteOptions(Guid.NewGuid()),maximumRows:2));Assert.IsFalse(statelessDelete.IsError,statelessDelete.Message+statelessDelete.Exception);Assert.AreEqual(1,statelessDelete.Result);Assert.IsFalse(statelessDelete.IsSaved);Assert.IsFalse(statelessDelete.IsDeleted);
        Assert.AreEqual(Guid.Empty,statelessInput.Id);Assert.AreEqual(5,explicitStateless.TransactionOperationIds.Count);
        var statelessCommit=await Timed("session-stateless-commit",()=>explicitStateless.CommitTransactionAsync());Assert.IsFalse(statelessCommit.IsError,statelessCommit.Message+statelessCommit.Exception);Assert.IsTrue(statelessCommit.IsSaved);Assert.IsTrue(statelessCommit.IsDeleted);Assert.AreEqual(4,statelessCommit.SavedCount);Assert.AreEqual(1,statelessCommit.DeletedCount);Assert.AreEqual(statelessId,statelessInput.Id);Assert.AreEqual(copyId,statelessCopy.Id);Assert.AreEqual("local-stateless",statelessInput.Description);
        var statelessOutside=await Timed("session-stateless-outside",()=>Outside(statelessId));Assert.AreEqual("stateless-updated",statelessOutside.Single().Name);Assert.AreEqual("stateless-set",statelessOutside.Single().Description);
        var statelessCopyOutside=await Timed("session-stateless-delete-outside",()=>Outside(copyId));Assert.IsTrue(statelessCopyOutside.Single().IsDeleted);Assert.IsFalse(statelessCopyOutside.Single().IsActive);
        await using var statelessDenied=CosmicStatelessSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result).Result;
        Assert.IsFalse((await Timed("session-stateless-foreign-begin",()=>statelessDenied.BeginTransactionAsync())).IsError);
        var deniedStatelessInput=new Holon{Id=statelessId,Name="forbidden-stateless",IsActive=true};var currentStatelessRevision=CosmicConcurrency.GetProviderRevisionId(statelessOutside.Single(),authority);
        var deniedStateless=await Timed("session-stateless-foreign-write",()=>statelessDenied.SaveAsync(new[]{deniedStatelessInput},new CosmicWriteOptions(Guid.NewGuid(),new Dictionary<Guid,Guid?>{{statelessId,currentStatelessRevision}})));Assert.IsTrue(deniedStateless.IsError);Assert.AreEqual("COSMIC_WRITE_FORBIDDEN",deniedStateless.ErrorCode);
        Assert.IsFalse((await Timed("session-stateless-foreign-rollback",()=>statelessDenied.RollbackTransactionAsync())).IsError);
        await using var statelessAbort=CosmicStatelessSession.Create(manager,adapter,access).Result;
        var statelessAbortName="stateless-abort-"+actor.ToString("N");var statelessAbortInput=new Holon{Id=Guid.Empty,Name=statelessAbortName,IsActive=true,IsPublic=false,IsNewHolon=true};
        Assert.IsFalse((await Timed("session-stateless-abort-begin",()=>statelessAbort.BeginTransactionAsync())).IsError);
        var statelessAbortInsert=await Timed("session-stateless-abort-insert",()=>statelessAbort.InsertAsync(new[]{statelessAbortInput},new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(statelessAbortInsert.IsError,statelessAbortInsert.Message+statelessAbortInsert.Exception);
        var statelessAbortRead=await Timed("session-stateless-abort-private",()=>statelessAbort.ReadAsync(statelessAbort.Query<Holon>().Result.Where(row=>row.Name==statelessAbortName).Result.Take(2).Result,maximumResults:2));Assert.IsFalse(statelessAbortRead.IsError,statelessAbortRead.Message+statelessAbortRead.Exception);var statelessAbortRow=statelessAbortRead.Result.Single();owned.Add(statelessAbortRow.Id);var statelessAbortRevision=CosmicConcurrency.GetProviderRevisionId(statelessAbortRow,authority);statelessAbortRow.Name="stateless-abort-updated";
        var statelessAbortUpdate=await Timed("session-stateless-abort-update",()=>statelessAbort.SaveAsync(new[]{statelessAbortRow},new CosmicWriteOptions(Guid.NewGuid(),new Dictionary<Guid,Guid?>{{statelessAbortRow.Id,statelessAbortRevision}})));Assert.IsFalse(statelessAbortUpdate.IsError,statelessAbortUpdate.Message+statelessAbortUpdate.Exception);
        Assert.IsFalse((await Timed("session-stateless-abort",()=>statelessAbort.RollbackTransactionAsync())).IsError);Assert.AreEqual(Guid.Empty,statelessAbortInput.Id);Assert.AreEqual(0,statelessAbortInput.Version);Assert.AreEqual("stateless-abort-updated",statelessAbortRow.Name);
        Assert.AreEqual(0,(await Timed("session-stateless-abort-outside",()=>Outside(statelessAbortRow.Id))).Count);
        var statelessDisposedInput=new Holon{Id=Guid.NewGuid(),Name="stateless-dispose",IsActive=true,IsPublic=false,IsNewHolon=true};owned.Add(statelessDisposedInput.Id);
        await using(var statelessDisposal=CosmicStatelessSession.Create(manager,adapter,access).Result)
        {
            Assert.IsFalse((await Timed("session-stateless-dispose-begin",()=>statelessDisposal.BeginTransactionAsync())).IsError);
            var disposedStatelessStage=await Timed("session-stateless-dispose-stage",()=>statelessDisposal.InsertAsync(new[]{statelessDisposedInput},new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(disposedStatelessStage.IsError,disposedStatelessStage.Message+disposedStatelessStage.Exception);
        }
        Assert.AreEqual(0,statelessDisposedInput.Version);Assert.AreEqual(0,(await Timed("session-stateless-dispose-outside",()=>Outside(statelessDisposedInput.Id))).Count);
        await using var pinnedStatement=CosmicStatelessSession.Create(manager,adapter,access).Result;var pinnedNewId=Guid.NewGuid();owned.Add(pinnedNewId);
        Assert.IsFalse((await Timed("session-stateless-pin-begin",()=>pinnedStatement.BeginTransactionAsync())).IsError);
        var pinSource=pinnedStatement.Query<Holon>().Result.Where(row=>row.Id==statelessId).Result.Take(1).Result;
        var pinnedResult=await Timed("session-stateless-pin-statement",()=>pinnedStatement.InsertFromQueryAsync<Holon,Holon>(pinSource,row=>
        {var rolledBack=pinnedStatement.RollbackTransactionAsync().GetAwaiter().GetResult();Assert.IsFalse(rolledBack.IsError,rolledBack.Message);return new Holon{Id=pinnedNewId,Name="never-outside-owner",IsActive=true};},new CosmicWriteOptions(Guid.NewGuid()),maximumRows:2));Assert.IsTrue(pinnedResult.IsError);Assert.AreEqual("COSMIC_TRANSACTION_STATE_INVALID",pinnedResult.ErrorCode);
        Assert.AreEqual(0,(await Timed("session-stateless-pin-outside",()=>Outside(pinnedNewId))).Count);
        var refusedPublicationId=Guid.NewGuid();owned.Add(refusedPublicationId);
        await using(var publicationRefusal=CosmicSession.Create(manager,adapter,access).Result)
        {
            var refusedPublication=new RefusedPublicationHolon{Id=refusedPublicationId,Name="owned-publication-refusal",Quantity=7,IsActive=true,IsPublic=false};refusedPublication.RejectPublication=true;
            Assert.IsFalse(publicationRefusal.Add(refusedPublication).IsError);
            Assert.IsFalse((await Timed("session-publication-refusal-begin",()=>publicationRefusal.BeginTransactionAsync())).IsError);
            var refusedStage=await Timed("session-publication-refusal-stage",()=>publicationRefusal.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Assert.IsFalse(refusedStage.IsError,refusedStage.Message+refusedStage.Exception);Assert.IsFalse(refusedStage.IsSaved);
            var refusedCommit=await Timed("session-publication-refusal-commit",()=>publicationRefusal.CommitTransactionAsync());Assert.IsTrue(refusedCommit.IsError);Assert.IsTrue(refusedCommit.IsSaved);Assert.IsTrue(refusedCommit.HasAnyHolonsChanged);Assert.AreEqual(1,refusedCommit.SavedCount);Assert.AreEqual("HOLON_SAVE_PUBLICATION_RECONCILIATION_REQUIRED",refusedCommit.ErrorCode);Assert.AreEqual(CosmicNativeTransactionState.Committed,publicationRefusal.TransactionState.Value);Assert.AreEqual(1,publicationRefusal.TransactionOperationIds.Count);
        }
        var refusedOutside=await Timed("session-publication-refusal-outside",()=>Outside(refusedPublicationId));Assert.AreEqual(1,refusedOutside.Count);Assert.AreEqual("7",refusedOutside.Single().MetaData["Quantity"].ToString());
        var heldEvidence=new Dictionary<string,bool>{["knownCommitSurvivesLocalPublicationFailure"]=true,["statelessHeldFreshUntrackedReads"]=true,["statelessPrecreatedLinqAndScalarEnlisted"]=true,["statelessExplicitConditionalUpdate"]=true,["statelessCompoundStatementsEnlisted"]=true,["statelessProvisionalFlagsWaitForCommit"]=true,["statelessIndependentOperationPublication"]=true,["statelessSourceLeaseRequiresFreshSnapshot"]=true,["statelessRollbackLeavesSourcesUnpublished"]=true,["statelessForeignWritesDenied"]=true,["statelessAsyncDisposeRollsBack"]=true,["statelessStatementCannotEscapeOwner"]=true,["plainClassHeldRowsAndScalars"]=true,["plainClassTrackingPreservesCaller"]=true,["plainClassKeysWaitForCommit"]=true,["plainClassPostFlushEditsPreserved"]=true,["plainClassRollbackRetainsPendingObjects"]=true,["plainClassOrdinarySaveAfterRollback"]=true,["plainClassHeldDeleteAcknowledged"]=true,["plainClassAsyncDisposeRollsBack"]=true,["cachedSplitFragmentsReauthorizeCurrentGrant"]=true,["explicitRefreshNeverAutoFlushes"]=true,["stagedReloadKeepsIdentityAndRevisionPrivate"]=true,["splitReloadDiscardsUnstagedDeleteAndEdits"]=true,["generatedParentsSamePrivatePlan"]=true,["earlierFlushParentIdentityResolved"]=true,["generatedParentIdsWaitForCommit"]=true,["generatedParentRollbackPreservesReferences"]=true,["generatedReferenceCyclesRefused"]=true,["generatedMixedCyclesRefused"]=true,["explicitParentConflictRefused"]=true,["heldSplitNativeReadYourWrites"]=true,["heldSplitTrackingNeverAcceptsProvisional"]=true,["heldSplitRepeatedFlushSameCommit"]=true,["heldSplitPostFlushEditsPreserved"]=true,["heldSplitStagedDeleteIncludesFragments"]=true,["heldSplitRollbackPreservesCallers"]=true,["stagedGeneratedDatabaseValuesDetached"]=true,["synchronousSplitDefaultsRefused"]=true,["synchronousSplitScalarRemainsNative"]=true,["detachedSplitHydrationNative"]=true,["detachedSplitDoesNotTrackOrRewrite"]=true,["pendingSplitValuesPreserved"]=true,["splitUpdateSameNativeUnitOfWork"]=true,["temporalSplitDefaultsRefused"]=true,["temporalUnrelatedModelsRemainAdmitted"]=true,["heldTemporalNativeArchive"]=true,["ordinaryTemporalIgnoresPendingEdits"]=true,["heldTemporalIgnoresUnflushedEdits"]=true,["heldTemporalCurrentGrantEnforced"]=true,["heldTemporalRollbackPreservesCaller"]=true,["heldGraphReadYourWrites"]=true,["heldGraphNodesChargeTotalBudget"]=true,["heldGraphRollbackPreservesCallers"]=true,["ordinaryUniqueKeyOwnerPreserved"]=true,["heldUniqueKeyReadYourWritesEnlisted"]=true,["heldUniqueKeyForeignHolderHidden"]=true,["stagedSaveThenDeletePublishesFinalState"]=true,["heldProjectedSetRowsEnlisted"]=true,["heldProjectedSetCountEnlisted"]=true,["heldProjectedSetNumericEnlisted"]=true,["heldSetSelectedCompositionEnlisted"]=true,["heldEntitySelectedCompositionEnlisted"]=true,["heldEntitySelectedCardinalityEnlisted"]=true,["heldEntitySelectedNumericEnlisted"]=true,["heldEntitySelectedAllEnlisted"]=true,["heldSelectedCompositionEnlisted"]=true,["heldSelectedCardinalityEnlisted"]=true,["heldSelectedNumericEnlisted"]=true,["heldSelectedAllEnlisted"]=true,["heldEntityCompositionEnlisted"]=true,["heldEntityProjectionEnlisted"]=true,["heldEntityCountEnlisted"]=true,["heldSetCountEnlisted"]=true,["heldSetProjectionEnlisted"]=true,["heldEntitySetsEnlisted"]=true,["heldJoinEnlisted"]=true,["heldProjectionEnlisted"]=true,["heldGroupingEnlisted"]=true,["heldEntityElementEnlisted"]=true,["heldSelectedScalarEnlisted"]=true,["heldCardinalityEnlisted"]=true,["publicHeldSession"]=true,["deferredIdentityAndRevisionAcceptance"]=true,
            ["precreatedFutureEnlists"]=true,["trackingResolvesOriginalWithoutAcceptance"]=true,["multipleFlushesOneNativeCommit"]=true,
            ["postFlushEditsPreserved"]=true,["lifecycleWaitsForCommit"]=true,["autoFlushAndRollbackPreservePendingEdits"]=true,["foreignWriteDenied"]=true};
        if (authority == ProviderType.SQLLiteDBOASIS) {
            heldEvidence.Add("sqliteManagedSavepointRestoresPrivatePublication", true);
            heldEvidence.Add("sqliteStatelessSavepointReleasesWriteLease", true);
            heldEvidence.Add("sqlitePocoSavepointKeepsRolledBackDeletePending", true);
        }
        return new NativeFixtureJourneyProof(heldEvidence.Count,23,heldEvidence);
    }
}

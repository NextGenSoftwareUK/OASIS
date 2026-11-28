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
        entity.Name=name="session-second";
        var second=await Timed("session-second-flush",()=>session.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(second.IsError,second.Message+second.Exception);Assert.IsFalse(second.IsSaved);Assert.AreEqual(Guid.Empty,entity.Id);
        entity.Name="session-unflushed-edit";
        var committed=await Timed("session-commit",()=>session.CommitTransactionAsync());
        Assert.IsFalse(committed.IsError,committed.Message+committed.Exception);Assert.IsTrue(committed.IsSaved);Assert.AreEqual(planned,entity.Id);Assert.AreEqual(actor,entity.ParentHolonId);
        Assert.AreEqual("session-unflushed-edit",entity.Name);Assert.AreEqual(2,before);Assert.AreEqual(2,after);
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
        Assert.AreEqual(Guid.Empty,abandoned.Id);Assert.AreEqual("session-unflushed-edit",entity.Name);Assert.AreEqual(2,after);Assert.AreEqual(3,before);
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
            await using var timeForeign=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result).Result;
            Assert.IsFalse((await timeForeign.BeginTransactionAsync()).IsError);
            var timeHidden=await Timed("session-temporal-foreign",()=>timeForeign.FindAsOfAsync<Holon>(temporal.Id,betweenVersions));
            Assert.IsFalse(timeHidden.IsError,timeHidden.Message+timeHidden.Exception);Assert.IsNull(timeHidden.Result);
            Assert.IsFalse((await timeForeign.RollbackTransactionAsync()).IsError);
            var timeRollback=await Timed("session-temporal-rollback",()=>temporalSession.RollbackTransactionAsync());
            Assert.IsFalse(timeRollback.IsError,timeRollback.Message+timeRollback.Exception);
            Assert.AreEqual("local-time-unflushed",temporal.Name);Assert.AreEqual(CosmicEntityState.Modified,temporalSession.State(temporal).Result);
            Assert.IsTrue(HolonChangeTracking.TryGetAcceptedRevision(temporal,authority,out var timeAccepted));Assert.AreEqual(timeRevision,timeAccepted);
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
        return new NativeFixtureJourneyProof(47,6,new Dictionary<string,bool>{["temporalSplitDefaultsRefused"]=true,["temporalUnrelatedModelsRemainAdmitted"]=true,["heldTemporalNativeArchive"]=true,["ordinaryTemporalIgnoresPendingEdits"]=true,["heldTemporalIgnoresUnflushedEdits"]=true,["heldTemporalCurrentGrantEnforced"]=true,["heldTemporalRollbackPreservesCaller"]=true,["heldGraphReadYourWrites"]=true,["heldGraphNodesChargeTotalBudget"]=true,["heldGraphRollbackPreservesCallers"]=true,["ordinaryUniqueKeyOwnerPreserved"]=true,["heldUniqueKeyReadYourWritesEnlisted"]=true,["heldUniqueKeyForeignHolderHidden"]=true,["stagedSaveThenDeletePublishesFinalState"]=true,["heldProjectedSetRowsEnlisted"]=true,["heldProjectedSetCountEnlisted"]=true,["heldProjectedSetNumericEnlisted"]=true,["heldSetSelectedCompositionEnlisted"]=true,["heldEntitySelectedCompositionEnlisted"]=true,["heldEntitySelectedCardinalityEnlisted"]=true,["heldEntitySelectedNumericEnlisted"]=true,["heldEntitySelectedAllEnlisted"]=true,["heldSelectedCompositionEnlisted"]=true,["heldSelectedCardinalityEnlisted"]=true,["heldSelectedNumericEnlisted"]=true,["heldSelectedAllEnlisted"]=true,["heldEntityCompositionEnlisted"]=true,["heldEntityProjectionEnlisted"]=true,["heldEntityCountEnlisted"]=true,["heldSetCountEnlisted"]=true,["heldSetProjectionEnlisted"]=true,["heldEntitySetsEnlisted"]=true,["heldJoinEnlisted"]=true,["heldProjectionEnlisted"]=true,["heldGroupingEnlisted"]=true,["heldEntityElementEnlisted"]=true,["heldSelectedScalarEnlisted"]=true,["heldCardinalityEnlisted"]=true,["publicHeldSession"]=true,["deferredIdentityAndRevisionAcceptance"]=true,
            ["precreatedFutureEnlists"]=true,["trackingResolvesOriginalWithoutAcceptance"]=true,["multipleFlushesOneNativeCommit"]=true,
            ["postFlushEditsPreserved"]=true,["lifecycleWaitsForCommit"]=true,["autoFlushAndRollbackPreservePendingEdits"]=true,["foreignWriteDenied"]=true});
    }
}

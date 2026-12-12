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
    private sealed class IsolationAdmissionProvider:ICosmicQueryStorageProvider,ICosmicNativeTransactionIsolationStorageProvider
    {
        internal int Opens;
        public ProviderType QueryProviderType=>ProviderType.MongoDBOASIS;
        public CosmicQueryCapabilities QueryCapabilities=>null!;
        public CosmicNativeTransactionIsolationLevel NativeIsolationLevel=>CosmicNativeTransactionIsolationLevel.Snapshot;
        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
            =>throw new InvalidOperationException("Managed isolation controls must not query storage.");
        public Task<OASISResult<ICosmicNativeTransactionCommands>> OpenCosmicNativeTransactionAsync(CosmicQueryReadAccess access,CosmicNativeTransactionOptions options,CancellationToken token=default)
        {Opens++;throw new InvalidOperationException("Unsupported isolation must refuse before native open.");}
    }
    [TestMethod]
    public async Task NativeIsolationAdmissionRefusesUnsupportedBeforeOpeningAndPreservesBounds()
    {
        Assert.IsNull(new CosmicNativeTransactionOptions().IsolationLevel);
        Assert.ThrowsException<ArgumentException>(()=>new CosmicNativeTransactionOptions((CosmicNativeTransactionIsolationLevel)int.MaxValue));
        var options=new CosmicNativeTransactionOptions(CosmicNativeTransactionIsolationLevel.Snapshot,maximumOperations:7,maximumRows:9,maximumSnapshotBytes:1024,durationMilliseconds:250);
        Assert.AreEqual(7,options.MaximumOperations);Assert.AreEqual(9,options.MaximumRows);
        Assert.AreEqual(1024,options.MaximumSnapshotBytes);Assert.AreEqual(TimeSpan.FromMilliseconds(250),options.Duration);
        Assert.AreEqual<CosmicNativeTransactionIsolationLevel?>(CosmicNativeTransactionIsolationLevel.Snapshot,options.IsolationLevel);
        var provider=new IsolationAdmissionProvider();
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2}};
        var manager=new HolonManager(null,dna,new ProviderManager(null,dna));
        var refused=await CosmicNativeTransaction.BeginAsync(manager,provider,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,
            new CosmicNativeTransactionOptions(CosmicNativeTransactionIsolationLevel.Serializable));
        Assert.IsTrue(refused.IsError);Assert.AreEqual("COSMIC_TRANSACTION_ISOLATION_UNSUPPORTED",refused.ErrorCode);
        Assert.AreEqual(0,provider.Opens);Assert.IsFalse(refused.IsSaved);Assert.IsFalse(refused.HasAnyHolonsChanged);
    }

    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeExplicitIsolationProfilesPreserveActualStoreVisibility(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyNativeIsolationJourney,
            nativeJourneySuffix:"-isolation-native.json");
    private static async Task<NativeFixtureJourneyProof> VerifyNativeIsolationJourney(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var profile=authority switch{
            ProviderType.MongoDBOASIS=>CosmicNativeTransactionIsolationLevel.Snapshot,
            ProviderType.SQLLiteDBOASIS=>CosmicNativeTransactionIsolationLevel.Serializable,
            ProviderType.Neo4jOASIS=>CosmicNativeTransactionIsolationLevel.ReadCommitted,
            _=>throw new AssertFailedException("Expected an isolated native fixture authority.")};
        Assert.AreEqual(profile,((ICosmicNativeTransactionIsolationStorageProvider)provider).NativeIsolationLevel);
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();
        var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;var scope=CosmicQueryScope.Named(authority).Result;
        var row=new Holon{Id=Guid.NewGuid(),Name="isolation-before",CreatedByAvatarId=actor,IsActive=true,IsPublic=false,IsNewHolon=true};
        owned.Add(row.Id);var writes=0;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var clock=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}}
        using(var seed=CosmicSession.Create(manager,adapter,access).Result)
        {
            Assert.IsFalse(seed.Add(row).IsError);
            var saved=await Timed("isolation-seed",()=>seed.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);writes++;
        }
        var query=CosmicQuery<Holon>.Create(scope).WithReadAccess(access).Result.Where(value=>value.Id==row.Id).Result.Take(2).Result;
        async Task<Holon> OutsideRead()
        {
            using var reader=CosmicSession.Create(manager,adapter,access).Result;
            var loaded=await reader.ReadAsync(query,maximumResults:2,trackResults:false);
            Assert.IsFalse(loaded.IsError,loaded.Message+loaded.Exception);return loaded.Result.Single();
        }
        async Task<bool> OutsideWrite(string name)
        {
            using var writer=CosmicSession.Create(manager,adapter,access).Result;
            var loaded=await writer.ReadAsync(query,maximumResults:2);Assert.IsFalse(loaded.IsError,loaded.Message+loaded.Exception);
            loaded.Result.Single().Name=name;
            var saved=await writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);writes++;return true;
        }
        var unsupported=profile==CosmicNativeTransactionIsolationLevel.Snapshot
            ?CosmicNativeTransactionIsolationLevel.Serializable:CosmicNativeTransactionIsolationLevel.Snapshot;
        var refused=await Timed("isolation-unsupported",()=>CosmicNativeTransaction.BeginAsync(manager,adapter,access,
            new CosmicNativeTransactionOptions(unsupported,maximumRows:16)));
        Assert.IsTrue(refused.IsError);Assert.AreEqual("COSMIC_TRANSACTION_ISOLATION_UNSUPPORTED",refused.ErrorCode);
        var opened=await Timed("isolation-open",()=>CosmicNativeTransaction.BeginAsync(manager,adapter,access,
            new CosmicNativeTransactionOptions(profile,maximumRows:16)));
        Assert.IsFalse(opened.IsError,opened.Message+opened.Exception);
        await using(var transaction=opened.Result)
        {
            Assert.AreEqual<CosmicNativeTransactionIsolationLevel?>(profile,transaction.IsolationLevel);
            var first=await Timed("isolation-first-read",()=>transaction.ReadAsync(query,2));
            Assert.IsFalse(first.IsError,first.Message+first.Exception);Assert.AreEqual("isolation-before",first.Result.Single().Name);
            Assert.AreEqual("isolation-before",(await Timed("isolation-outside-before",OutsideRead)).Name);
            await Timed("isolation-outside-write-attempt",async()=>{
                if(authority!=ProviderType.SQLLiteDBOASIS)return await OutsideWrite("isolation-outside");
                var blocked=await CosmicNativeTransaction.BeginAsync(manager,adapter,access,
                    new CosmicNativeTransactionOptions(profile,maximumRows:16,durationMilliseconds:200));
                if(!blocked.IsError&&blocked.Result!=null)await blocked.Result.DisposeAsync();
                Assert.IsTrue(blocked.IsError,"SQLite Serializable IMMEDIATE must exclude a second native writer.");
                Assert.IsTrue(blocked.ErrorCode is "COSMIC_TRANSACTION_OPEN_FAILED" or "COSMIC_TRANSACTION_CANCELLED",blocked.ErrorCode);
                Assert.IsNotNull(blocked.Exception,"Writer exclusion must be a native SDK failure, not unsupported isolation.");
                return true;
            });
            var repeated=await Timed("isolation-repeat-read",()=>transaction.ReadAsync(query,2));
            Assert.IsFalse(repeated.IsError,repeated.Message+repeated.Exception);
            Assert.AreEqual(authority==ProviderType.Neo4jOASIS?"isolation-outside":"isolation-before",repeated.Result.Single().Name,
                "Mongo keeps its snapshot; SQLite excludes writers; Neo ReadCommitted sees their committed changes.");
            var rolledBack=await Timed("isolation-rollback",()=>transaction.RollbackAsync());
            Assert.IsFalse(rolledBack.IsError,rolledBack.Message+rolledBack.Exception);Assert.IsFalse(rolledBack.IsSaved);
            Assert.AreEqual(CosmicNativeTransactionState.RolledBack,transaction.State);
        }
        await Timed("isolation-write-after-release",()=>OutsideWrite("isolation-released"));
        Assert.AreEqual("isolation-released",(await Timed("isolation-final-read",OutsideRead)).Name);
        Assert.AreEqual(authority==ProviderType.SQLLiteDBOASIS?2:3,writes);
        return new NativeFixtureJourneyProof(7,writes,new Dictionary<string,bool>{
            ["explicitNativeIsolationProfile"]=true,["unsupportedIsolationRefusedBeforeOwner"]=true,
            ["fixedProviderIsolationTruthfullyReported"]=true,["nativeWithinOwnerVisibility"]=true,
            ["outsideChangesRespectAcceptedIsolation"]=true,["rollbackReleasesNativeOwner"]=true,["freshWriterAfterRelease"]=true});
    }
}

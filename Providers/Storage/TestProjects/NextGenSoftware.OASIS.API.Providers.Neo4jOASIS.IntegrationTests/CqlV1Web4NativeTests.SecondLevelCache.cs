using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Security;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    // O09/O10: opt-in shared Redis second-level entity cache and query cache over a real native store.
    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeSecondLevelCacheServesAuthorizedFreshRowsFromRedis(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,
            nativeJourney:VerifySecondLevelCacheJourney,nativeJourneySuffix:"-second-level-cache-native.json");

    // Counts the native query calls a session makes, at the adapter boundary.
    private sealed class CountingQueryAdapter(ICosmicQueryStorageProvider inner) : ICosmicQueryStorageProvider
    {
        public int Calls;
        public ProviderType QueryProviderType=>inner.QueryProviderType;
        public CosmicQueryCapabilities QueryCapabilities=>inner.QueryCapabilities;
        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {Interlocked.Increment(ref Calls);return inner.ExecuteCosmicQueryAsync(plan,maximumResults,cancellationToken);}
    }

    private static async Task<NativeFixtureJourneyProof> VerifySecondLevelCacheJourney(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var redisEndpoint=Environment.GetEnvironmentVariable("OASIS_COSMIC_CACHE_REDIS");
        Assert.IsFalse(string.IsNullOrWhiteSpace(redisEndpoint),"OASIS_COSMIC_CACHE_REDIS must name the owned test Redis.");
        StringAssert.StartsWith(redisEndpoint,"127.0.0.1:","Only an owned loopback Redis is admitted.");
        var adapter=(ICosmicQueryStorageProvider)provider;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{
            HyperDriveMode=HyperDriveModes.V2,StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var encryption=new HolonMetadataEncryptionPolicy("second-level-cache","fixture-key-v1",new RecoveryPreparationKeys(),new[]{"COSMIC.Tenant"});
        HolonManager Manager(){var value=new HolonManager(provider,dna,registry);value.MetadataEncryptionPolicy=encryption;return value;}
        var prefix="cosmic-slc-"+Guid.NewGuid().ToString("N")[..12];
        CosmicSecondLevelCacheOptions Options(string keyPrefix,TimeSpan? ttl=null,string? endpoint=null,
            CosmicCacheUnavailableBehavior behaviour=CosmicCacheUnavailableBehavior.ReturnError)
            =>new(){RedisConfiguration=endpoint??redisEndpoint,KeyPrefix=keyPrefix,TimeToLive=ttl??TimeSpan.FromSeconds(30),
                WhenUnavailable=behaviour,ConnectTimeoutMilliseconds=500,OperationTimeoutMilliseconds=1000};
        async Task<CosmicSecondLevelCache> Connect(CosmicSecondLevelCacheOptions options)
        {var cache=await CosmicSecondLevelCache.ConnectRedisAsync(options);Assert.IsFalse(cache.IsError,cache.Message+cache.Exception);return cache.Result;}
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var clock=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings[name]=clock.ElapsedMilliseconds;}}
        void Saved(OASISResult<IEnumerable<IHolon>> result)
        {Assert.IsFalse(result.IsError,result.Message+result.Exception);Assert.IsTrue(result.IsSaved);Assert.IsFalse(result.IsWarning,result.Message);}
        var actor=Guid.NewGuid();var stranger=Guid.NewGuid();
        var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var secret="slc-secret-"+Guid.NewGuid().ToString("N");
        var checks=0;var writes=0;

        using var redis=await ConnectionMultiplexer.ConnectAsync(redisEndpoint!);
        var server=redis.GetServer(redis.GetEndPoints().Single());
        var db=redis.GetDatabase();
        RedisKey[] Keys(string keyPrefix)=>server.Keys(pattern:keyPrefix+":*",pageSize:500).ToArray();
        var caches=new List<CosmicSecondLevelCache>();
        try
        {
            var managerA=Manager();var managerB=Manager();
            var cacheA=await Connect(Options(prefix));caches.Add(cacheA);
            var cacheB=await Connect(Options(prefix));caches.Add(cacheB);
            Assert.IsTrue(cacheA.IsSubscribed&&cacheB.IsSubscribed);
            Assert.IsFalse(managerA.UseSecondLevelCache(cacheA).IsError);Assert.IsFalse(managerB.UseSecondLevelCache(cacheB).IsError);
            var counter=new CountingQueryAdapter(adapter);
            CosmicSession Session(HolonManager manager,CosmicQueryReadAccess reader,string tenant,CosmicSecondLevelCache? cache)
            {
                var session=CosmicSession.Create(manager,counter,reader).Result;
                Assert.IsFalse(session.SetTenant(tenant).IsError);
                if(cache!=null){var used=session.UseSecondLevelCache(cache);Assert.IsFalse(used.IsError,used.Message);}
                return session;
            }
            Holon New(string name){var row=new Holon{Id=Guid.NewGuid(),Name=name,CreatedByAvatarId=actor,IsActive=true,IsPublic=false,IsNewHolon=true,
                MetaData=new(){["secret"]=secret}};owned.Add(row.Id);return row;}

            // Seed two tenant-a rows and one tenant-b row through cache-enabled sessions.
            var alpha=New("slc alpha");var beta=New("slc beta");var other=New("slc other tenant");
            using(var seed=Session(managerA,access,"tenant-a",cacheA))
            {
                Assert.IsFalse(seed.Add(alpha).IsError);Assert.IsFalse(seed.Add(beta).IsError);
                Saved(await Timed("seed-tenant-a",()=>seed.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()))));writes++;
            }
            using(var seed=Session(managerA,access,"tenant-b",cacheA))
            {
                Assert.IsFalse(seed.Add(other).IsError);
                Saved(await Timed("seed-tenant-b",()=>seed.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()))));writes++;
            }
            var tenantA=new[]{alpha.Id,beta.Id};
            CosmicQuery<Holon> Rows(CosmicSession session)
                =>session.Query<Holon>().Result.Where(row=>tenantA.Contains(row.Id)||row.Id==other.Id).Result.OrderBy(row=>row.Name).Result;

            // 1. Opt-in default is off: sessions without the cache leave Redis untouched and read natively every time.
            var keysBefore=Keys(prefix).Length;
            using(var plain=CosmicSession.Create(managerA,counter,access).Result)
            {
                Assert.IsNull(plain.SecondLevelCache);
                var before=counter.Calls;
                var first=await plain.FindAsync<Holon>(alpha.Id);Assert.IsFalse(first.IsError,first.Message);
                Assert.IsFalse(plain.Detach(first.Result).IsError);
                var second=await plain.FindAsync<Holon>(alpha.Id);Assert.IsFalse(second.IsError,second.Message);
                Assert.AreEqual(before+2,counter.Calls,"Without opt-in each read is native.");
            }
            Assert.AreEqual(keysBefore,Keys(prefix).Length,"An uncached session writes nothing to Redis.");
            Assert.AreEqual(0L,cacheA.Statistics.EntityHits+cacheA.Statistics.EntityMisses+cacheA.Statistics.QueryHits+cacheA.Statistics.QueryMisses);
            using(var unbound=CosmicSession.Create(Manager(),counter,access).Result)
            {
                var refused=unbound.UseSecondLevelCache(cacheA);
                Assert.IsTrue(refused.IsError);Assert.AreEqual("COSMIC_CACHE_INVALIDATION_UNBOUND",refused.ErrorCode);
            }
            var undeclared=await CosmicSecondLevelCache.ConnectRedisAsync(new CosmicSecondLevelCacheOptions{RedisConfiguration=redisEndpoint,KeyPrefix=prefix});
            Assert.IsTrue(undeclared.IsError);Assert.AreEqual("COSMIC_CACHE_CONFIGURATION_INVALID",undeclared.ErrorCode);
            checks++;

            // 2. Entity hit: the first key lookup fills Redis, a fresh session is then served from it with no native call.
            using(var first=Session(managerA,access,"tenant-a",cacheA))
            {
                var before=counter.Calls;
                var miss=await Timed("entity-miss",()=>first.FindAsync<Holon>(alpha.Id));
                Assert.IsFalse(miss.IsError,miss.Message+miss.Exception);Assert.AreEqual("slc alpha",miss.Result.Name);
                Assert.AreEqual(before+1,counter.Calls);Assert.AreEqual(1L,cacheA.Statistics.EntityMisses);
            }
            using(var second=Session(managerA,access,"tenant-a",cacheA))
            {
                var before=counter.Calls;
                var hit=await Timed("entity-hit",()=>second.FindAsync<Holon>(alpha.Id));
                Assert.IsFalse(hit.IsError,hit.Message+hit.Exception);
                Assert.AreEqual(before,counter.Calls,"An entity hit makes no native call.");
                Assert.AreEqual(1L,cacheA.Statistics.EntityHits);
                Assert.AreEqual("slc alpha",hit.Result.Name);Assert.AreEqual(actor,hit.Result.CreatedByAvatarId);
                Assert.AreEqual(secret,hit.Result.MetaData["secret"]?.ToString(),"Decryption runs after the cache.");
                Assert.AreEqual(CosmicEntityState.Unchanged,second.State(hit.Result).Result,"A hit is tracked like a native read.");
            }
            checks++;

            // 3. Query hit: the same normalized plan, actor, tenant and model is served from Redis.
            IReadOnlyList<Holon> firstRows;
            using(var q1=Session(managerA,access,"tenant-a",cacheA))
            {
                var before=counter.Calls;
                var rows=await Timed("query-miss",()=>q1.ReadAsync(Rows(q1),10));
                Assert.IsFalse(rows.IsError,rows.Message+rows.Exception);firstRows=rows.Result;
                CollectionAssert.AreEqual(new[]{"slc alpha","slc beta"},rows.Result.Select(row=>row.Name).ToArray(),"Tenant b never appears.");
                Assert.AreEqual(before+1,counter.Calls);Assert.AreEqual(1L,cacheA.Statistics.QueryMisses);
            }
            using(var q2=Session(managerA,access,"tenant-a",cacheA))
            {
                var before=counter.Calls;
                var rows=await Timed("query-hit",()=>q2.ReadAsync(Rows(q2),10));
                Assert.IsFalse(rows.IsError,rows.Message+rows.Exception);
                Assert.AreEqual(before,counter.Calls,"A query hit makes no native call.");Assert.AreEqual(1L,cacheA.Statistics.QueryHits);
                CollectionAssert.AreEqual(firstRows.Select(row=>row.Id).ToArray(),rows.Result.Select(row=>row.Id).ToArray());
                Assert.IsTrue(rows.Result.All(row=>row.MetaData["secret"]?.ToString()==secret));
            }
            checks++;

            // 4. Redis holds only the stored canonical (encrypted) form, never the decrypted secret.
            var cachedKeys=Keys(prefix);
            Assert.IsTrue(cachedKeys.Any(key=>key.ToString().StartsWith(prefix+":e:")),"An entity entry exists.");
            Assert.IsTrue(cachedKeys.Any(key=>key.ToString().StartsWith(prefix+":q:")),"A query entry exists.");
            var inspected=0;
            foreach(var key in cachedKeys)
            {
                var value=(string?)await db.StringGetAsync(key);if(value==null)continue;inspected++;
                Assert.IsFalse(value.Contains(secret),"Redis value "+key+" holds a decrypted secret.");
                Assert.IsFalse(key.ToString().Contains(secret));
                if(key.ToString().StartsWith(prefix+":e:")||key.ToString().StartsWith(prefix+":q:"))
                    StringAssert.Contains(value,"__oasis_enc__","Entries keep the encryption envelope.");
            }
            Assert.IsTrue(inspected>=2);
            checks++;

            // 5. Read-your-writes: the writer's acknowledged SaveChanges invalidates its entries at once.
            using(var writer=Session(managerA,access,"tenant-a",cacheA))
            {
                var loaded=await writer.FindAsync<Holon>(alpha.Id);Assert.IsFalse(loaded.IsError,loaded.Message);
                loaded.Result.Name="slc alpha v2";
                Saved(await Timed("read-your-writes-save",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()))));writes++;
            }
            Assert.IsFalse(await db.KeyExistsAsync(prefix+":e:"+adapter.QueryProviderType+":"+alpha.Id.ToString("N")),"The written entity entry is removed.");
            using(var reader=Session(managerA,access,"tenant-a",cacheA))
            {
                var before=counter.Calls;
                var fresh=await reader.FindAsync<Holon>(alpha.Id);Assert.IsFalse(fresh.IsError,fresh.Message);
                Assert.AreEqual("slc alpha v2",fresh.Result.Name);Assert.AreEqual(before+1,counter.Calls,"The invalidated entry is re-read natively.");
                Assert.IsFalse(reader.Detach(fresh.Result).IsError);
                var rows=await reader.ReadAsync(Rows(reader),10);Assert.IsFalse(rows.IsError,rows.Message);
                CollectionAssert.AreEqual(new[]{"slc alpha v2","slc beta"},rows.Result.Select(row=>row.Name).ToArray(),"The query entry was invalidated too.");
                Assert.AreEqual(before+2,counter.Calls);
            }
            checks++;

            // 6. Cross-node invalidation: manager B (its own Redis connection) caches beta; a write through manager A
            //    replaces the shared stamps and B receives the pub/sub invalidation.
            using(var b1=Session(managerB,access,"tenant-a",cacheB))
            {var filled=await b1.FindAsync<Holon>(beta.Id);Assert.IsFalse(filled.IsError,filled.Message);Assert.AreEqual("slc beta",filled.Result.Name);}
            using(var b2=Session(managerB,access,"tenant-a",cacheB))
            {
                var before=counter.Calls;var hit=await b2.FindAsync<Holon>(beta.Id);Assert.IsFalse(hit.IsError,hit.Message);
                Assert.AreEqual(before,counter.Calls);Assert.AreEqual(1L,cacheB.Statistics.EntityHits);
            }
            var received=cacheB.Statistics.InvalidationsReceived;
            using(var writer=Session(managerA,access,"tenant-a",cacheA))
            {
                var loaded=await writer.FindAsync<Holon>(beta.Id);Assert.IsFalse(loaded.IsError,loaded.Message);
                loaded.Result.Name="slc beta v2";
                Saved(await Timed("cross-node-save",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()))));writes++;
            }
            for(var wait=0;wait<50&&cacheB.Statistics.InvalidationsReceived==received;wait++)await Task.Delay(100);
            Assert.IsTrue(cacheB.Statistics.InvalidationsReceived>received,"Node B received the pub/sub invalidation.");
            using(var b3=Session(managerB,access,"tenant-a",cacheB))
            {
                var before=counter.Calls;var fresh=await b3.FindAsync<Holon>(beta.Id);Assert.IsFalse(fresh.IsError,fresh.Message);
                Assert.AreEqual("slc beta v2",fresh.Result.Name,"Node B never serves the overwritten row.");Assert.AreEqual(before+1,counter.Calls);
            }
            checks++;

            // 7. TTL expiry: entries expire in Redis after the configured time to live.
            var ttlPrefix=prefix+"-ttl";
            var cacheT=await Connect(Options(ttlPrefix,TimeSpan.FromSeconds(2)));caches.Add(cacheT);
            var managerT=Manager();Assert.IsFalse(managerT.UseSecondLevelCache(cacheT).IsError);
            using(var t1=Session(managerT,access,"tenant-a",cacheT)){Assert.IsFalse((await t1.FindAsync<Holon>(alpha.Id)).IsError);}
            var entityKey=ttlPrefix+":e:"+adapter.QueryProviderType+":"+alpha.Id.ToString("N");
            Assert.IsTrue(await db.KeyExistsAsync(entityKey));
            var ttl=await db.KeyTimeToLiveAsync(entityKey);Assert.IsTrue(ttl.HasValue&&ttl.Value<=TimeSpan.FromSeconds(2));
            using(var t2=Session(managerT,access,"tenant-a",cacheT))
            {var before=counter.Calls;Assert.IsFalse((await t2.FindAsync<Holon>(alpha.Id)).IsError);Assert.AreEqual(before,counter.Calls);}
            await Task.Delay(3000);
            Assert.IsFalse(await db.KeyExistsAsync(entityKey),"Redis expired the entry.");
            using(var t3=Session(managerT,access,"tenant-a",cacheT))
            {
                var before=counter.Calls;var expired=await t3.FindAsync<Holon>(alpha.Id);Assert.IsFalse(expired.IsError,expired.Message);
                Assert.AreEqual("slc alpha v2",expired.Result.Name);Assert.AreEqual(before+1,counter.Calls,"An expired entry is re-read natively.");
                Assert.AreEqual(2L,cacheT.Statistics.EntityMisses);Assert.AreEqual(1L,cacheT.Statistics.EntityHits);
            }
            checks++;

            // 8. A reader without permission never gets a cached row: cache alpha as its owner, then read as a stranger.
            using(var ownerRead=Session(managerA,access,"tenant-a",cacheA))
            {var before=counter.Calls;Assert.IsFalse((await ownerRead.FindAsync<Holon>(alpha.Id)).IsError);Assert.AreEqual(before,counter.Calls,"Alpha is cached by its owner.");}
            var refusedBefore=cacheA.Statistics.Refused;var hitsBefore=cacheA.Statistics.EntityHits;
            using(var foreign=Session(managerA,CosmicQueryReadAccess.OwnerOrPublic(stranger).Result,"tenant-a",cacheA))
            {
                var before=counter.Calls;
                var denied=await foreign.FindAsync<Holon>(alpha.Id);
                Assert.IsFalse(denied.IsError,denied.Message);Assert.IsNull(denied.Result,"The stranger gets no row.");
                Assert.AreEqual(before+1,counter.Calls,"The refusal is decided by the native read, not by the cache.");
                var rows=await foreign.ReadAsync(Rows(foreign),10);Assert.IsFalse(rows.IsError,rows.Message);Assert.AreEqual(0,rows.Result.Count);
                Assert.AreEqual(0,foreign.Statistics.EntityCount);
            }
            Assert.AreEqual(refusedBefore+1,cacheA.Statistics.Refused);Assert.AreEqual(hitsBefore,cacheA.Statistics.EntityHits);
            checks++;

            // 9. Tenant isolation: tenant b cannot be served tenant a's cached entity or query result.
            using(var tenantB=Session(managerA,access,"tenant-b",cacheA))
            {
                var before=counter.Calls;
                var crossed=await tenantB.FindAsync<Holon>(alpha.Id);Assert.IsFalse(crossed.IsError,crossed.Message);
                Assert.IsNull(crossed.Result,"Tenant b never receives tenant a's cached row.");Assert.AreEqual(before+1,counter.Calls);
                var rows=await tenantB.ReadAsync(Rows(tenantB),10);Assert.IsFalse(rows.IsError,rows.Message);
                CollectionAssert.AreEqual(new[]{"slc other tenant"},rows.Result.Select(row=>row.Name).ToArray(),"Query keys include the tenant.");
            }
            Assert.AreEqual(refusedBefore+2,cacheA.Statistics.Refused);
            checks++;

            // 10. Redis unavailable: the declared behaviour decides. ReturnError never reads or returns data;
            //     BypassCache reads natively and counts the bypass; a write keeps its commit and reports the lost invalidation.
            const string dead="127.0.0.1:1";
            var cacheErr=await Connect(Options(prefix+"-down",endpoint:dead));caches.Add(cacheErr);
            Assert.IsFalse(cacheErr.IsSubscribed);
            var managerE=Manager();Assert.IsFalse(managerE.UseSecondLevelCache(cacheErr).IsError);
            using(var down=Session(managerE,access,"tenant-a",cacheErr))
            {
                var before=counter.Calls;
                var found=await down.FindAsync<Holon>(alpha.Id);
                Assert.IsTrue(found.IsError);Assert.AreEqual("COSMIC_CACHE_UNAVAILABLE",found.ErrorCode);Assert.IsNull(found.Result);
                var rows=await down.ReadAsync(Rows(down),10);
                Assert.IsTrue(rows.IsError);Assert.AreEqual("COSMIC_CACHE_UNAVAILABLE",rows.ErrorCode);
                Assert.AreEqual(before,counter.Calls,"ReturnError reads nothing natively either.");Assert.AreEqual(0,down.Statistics.EntityCount);
            }
            var cacheBypass=await Connect(Options(prefix+"-bypass",endpoint:dead,behaviour:CosmicCacheUnavailableBehavior.BypassCache));caches.Add(cacheBypass);
            var managerP=Manager();Assert.IsFalse(managerP.UseSecondLevelCache(cacheBypass).IsError);
            using(var bypass=Session(managerP,access,"tenant-a",cacheBypass))
            {
                var before=counter.Calls;
                var found=await bypass.FindAsync<Holon>(alpha.Id);Assert.IsFalse(found.IsError,found.Message);
                Assert.AreEqual("slc alpha v2",found.Result.Name);Assert.AreEqual(before+1,counter.Calls);
                Assert.AreEqual(1L,cacheBypass.Statistics.Bypassed);
                var unavailableWrite=New("slc unavailable write");
                Assert.IsFalse(bypass.Add(unavailableWrite).IsError);
                var written=await bypass.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));writes++;
                Assert.IsFalse(written.IsError,written.Message);Assert.IsTrue(written.IsSaved,"The committed write is not reported as failed.");
                Assert.IsTrue(written.IsWarning);StringAssert.Contains(written.Message,"COSMIC_CACHE_INVALIDATION_FAILED");
                Assert.AreEqual(1,cacheBypass.PendingInvalidations,"The lost invalidation is retained for retry.");
            }
            checks++;

            return new NativeFixtureJourneyProof(checks,writes,new Dictionary<string,bool>{
                ["optInDefaultOff"]=true,["entityHitNoNativeCall"]=true,["queryHitNoNativeCall"]=true,
                ["noDecryptedSecretInRedis"]=true,["readYourWrites"]=true,["crossNodePubSubInvalidation"]=true,
                ["ttlExpiry"]=true,["strangerNeverServedFromCache"]=true,["tenantIsolation"]=true,
                ["unavailableBehaviourDeclared"]=true});
        }
        finally
        {
            foreach(var cache in caches)cache.Dispose();
            foreach(var keyPrefix in new[]{prefix,prefix+"-ttl"})
            {
                var keys=Keys(keyPrefix);
                if(keys.Length>0)await db.KeyDeleteAsync(keys);
                Assert.AreEqual(0,Keys(keyPrefix).Length,"Owned cache keys are removed.");
            }
        }
    }
}

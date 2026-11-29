using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using MongoProvider=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    public sealed class UniqueIndexHolon:Holon
    {
        public string? Label {get;set;}
        public long Rank {get;set;}
    }
    private static CosmicModelBuilder UniqueIndexModel()
    {
        var builder=new CosmicModelBuilder();var entity=builder.Entity<UniqueIndexHolon>();
        entity.Property(row=>row.Label).HasMetadataKey("unique_label");
        entity.Property(row=>row.Rank).HasMetadataKey("unique_rank");
        entity.HasUniqueIndex("canonical_unique",CosmicNativeUniqueIndexPolicy.NativeStoredDomainIgnoreMissingAndNull,row=>row.Name);
        entity.HasUniqueIndex("mapped_unique",CosmicNativeUniqueIndexPolicy.NativeStoredDomainIgnoreMissingAndNull,row=>row.Label,row=>row.Rank);
        return builder;
    }
    [TestMethod]
    public async Task NativeUniqueModelPolicyRequiresExplicitCoverageAndOperatorAdmission()
    {
        var builder=UniqueIndexModel();var built=builder.Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);
        Assert.IsTrue(built.Result.Indexes.All(index=>index.IsUnique&&!index.FullLogicalUniqueCoverage));
        Assert.IsTrue(built.Result.Indexes.All(index=>index.UniquenessPolicy==CosmicNativeUniqueIndexPolicy.NativeStoredDomainIgnoreMissingAndNull));
        Assert.ThrowsException<ArgumentException>(()=>builder.Entity<UniqueIndexHolon>().HasUniqueIndex("logical",CosmicNativeUniqueIndexPolicy.FullLogicalQueryValues,row=>row.Name));
        Assert.ThrowsException<ArgumentException>(()=>builder.Entity<UniqueIndexHolon>().HasUniqueIndex("undefined",(CosmicNativeUniqueIndexPolicy)0,row=>row.Name));
        foreach(var provider in new[]{ProviderType.MongoDBOASIS,ProviderType.SQLLiteDBOASIS,ProviderType.Neo4jOASIS})
        {
            var probe=new MetadataIndexSpecificationProbe(provider);
            foreach(var declaration in built.Result.Indexes)
            {
                var described=await new CosmicNativeIndexOperator(built.Result,probe,new IndexHostAdmission(true))
                    .ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect);
                Assert.IsFalse(described.IsError,described.Message);
                var specification=probe.Captured!;Assert.IsTrue(specification.IsUnique);Assert.IsFalse(specification.FullLogicalUniqueCoverage);
                Assert.IsFalse(specification.QueryDefaultsImputed);Assert.IsFalse(specification.MissingOrNullScalarMembersParticipate);
                Assert.AreEqual(provider==ProviderType.MongoDBOASIS&&specification.HasMetadata,specification.LegacyMongoArrayOfArraysExcluded);
                Assert.AreEqual(provider==ProviderType.Neo4jOASIS?"RelationshipUniquenessConstraint":"UniqueIndex",specification.SchemaKind);
            }
            var deniedProbe=new MetadataIndexSpecificationProbe(provider);
            var denied=await new CosmicNativeIndexOperator(built.Result,deniedProbe,new IndexHostAdmission(false))
                .ExecuteAsync(built.Result.Indexes[0],CosmicNativeIndexOperation.Create);
            Assert.IsTrue(denied.IsError);Assert.IsNull(deniedProbe.Captured);
        }
        builder.Entity<UniqueIndexHolon>().HasIndex("canonical_unique",row=>row.Name);
        Assert.IsTrue(built.Result.Indexes.Single(index=>index.Name=="canonical_unique").IsUnique);
        Assert.IsFalse(builder.Build().Result.Indexes.Single(index=>index.Name=="canonical_unique").IsUnique);
    }
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeUniqueIndexesAndConstraintsRejectDuplicatesAtomicallyAndDropCleanly(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyUniqueModelIndexes,
            nativeJourneySuffix:"-unique-model-index-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyUniqueModelIndexes(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();
        var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;var built=UniqueIndexModel().Build();
        Assert.IsFalse(built.IsError,built.Message+built.Exception);var model=built.Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var clock=Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}}
        var prefix="unique_"+Guid.NewGuid().ToString("N");
        UniqueIndexHolon New(string name,string? label,long rank)
        {
            var row=new UniqueIndexHolon{Id=Guid.NewGuid(),Name=name,Label=label,Rank=rank,
                Description="original",CreatedByAvatarId=actor,CreatedDate=DateTime.UtcNow,IsActive=true,IsPublic=false,IsNewHolon=true,
                Version=1,VersionId=Guid.NewGuid()};
            owned.Add(row.Id);return row;
        }
        var first=New(prefix+"_A","alpha",42);var second=New(prefix+"_B","alpha",43);
        var nullOne=New(prefix+"_null1",null,42);var nullTwo=New(prefix+"_null2",null,42);
        var mongo=provider as MongoProvider;var legacy=mongo==null?null:New(prefix+"_legacy","alpha",42);
        var seed=new[]{first,second,nullOne,nullTwo}.Concat(legacy==null?Array.Empty<UniqueIndexHolon>():new[]{legacy}).ToArray();
        using(var writer=CosmicSession.Create(manager,adapter,access,model).Result)
        {
            foreach(var row in seed)Assert.IsFalse(writer.Add(row).IsError);
            var saved=await Timed("unique-seed",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        IMongoCollection<BsonDocument>? collection=null;byte[]? legacyBytes=null;
        if(mongo!=null)
        {
            collection=mongo.Database.MongoDB.GetCollection<BsonDocument>("Holon");
            var filter=new BsonDocument("HolonId",legacy!.Id.ToString("D"));var stored=await collection.Find(filter).SingleAsync();
            var encoded=new BsonArray(stored["MetaData"].AsBsonDocument.Elements.Select(item=>new BsonArray{item.Name,item.Value}));
            var changed=await collection.UpdateOneAsync(filter,Builders<BsonDocument>.Update.Set("MetaData",encoded));Assert.AreEqual(1L,changed.ModifiedCount);
            legacyBytes=new BsonDocument("metadata",(await collection.Find(filter).SingleAsync())["MetaData"]).ToBson();
        }
        async Task<IReadOnlyList<UniqueIndexHolon>> Read(Guid id,CosmicQueryReadAccess policy)
        {
            using var reader=CosmicSession.Create(manager,adapter,policy,model).Result;
            var root=reader.Query<UniqueIndexHolon>();Assert.IsFalse(root.IsError,root.Message);
            var query=root.Result.Where(row=>row.Id==id);Assert.IsFalse(query.IsError,query.Message);
            var result=await reader.ReadAsync(query.Result,trackResults:false);Assert.IsFalse(result.IsError,result.Message+result.Exception);return result.Result;
        }
        var beforeA=(await Timed("unique-before-A",()=>Read(first.Id,access))).Single();
        var beforeB=(await Timed("unique-before-B",()=>Read(second.Id,access))).Single();
        var revisionA=CosmicConcurrency.GetProviderRevisionId(beforeA,authority);var revisionB=CosmicConcurrency.GetProviderRevisionId(beforeB,authority);
        Assert.IsTrue(revisionA.HasValue&&revisionB.HasValue);
        var schema=new CosmicNativeIndexOperator(model,(ICosmicNativeIndexSchemaProvider)provider,new IndexHostAdmission(true));
        var canonical=model.Indexes.Single(index=>index.Name=="canonical_unique");
        var metadata=model.Indexes.Single(index=>index.Name=="mapped_unique");
        async Task Create(CosmicModelIndex declaration,string label)
        {
            var absent=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect);Assert.IsFalse(absent.IsError,absent.Message+absent.Exception);Assert.IsFalse(absent.Result.Exists);
            var created=await Timed("unique-create-"+label,()=>schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Create));
            Assert.IsFalse(created.IsError,created.Message+created.Exception);Assert.IsTrue(created.Result.Exists&&created.Result.SchemaChanged&&created.Result.Specification.IsUnique);
            Assert.IsFalse(created.Result.Specification.FullLogicalUniqueCoverage);
            Assert.AreEqual(authority==ProviderType.MongoDBOASIS&&created.Result.Specification.HasMetadata,created.Result.Specification.LegacyMongoArrayOfArraysExcluded);
            var inspected=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect);
            Assert.IsFalse(inspected.IsError,inspected.Message+inspected.Exception);Assert.IsTrue(inspected.Result.Exists);
        }
        UniqueIndexHolon? retry=null;
        try
        {
            await Create(canonical,"canonical");await Create(metadata,"metadata");
            Assert.AreEqual(1,(await Read(nullOne.Id,access)).Count);Assert.AreEqual(1,(await Read(nullTwo.Id,access)).Count);
            if(legacy!=null)
            {
                var legacyRead=(await Read(legacy.Id,access)).Single();Assert.AreEqual("alpha",legacyRead.Label);Assert.AreEqual(42L,legacyRead.Rank);
                Assert.AreEqual(beforeA.Label,legacyRead.Label);Assert.AreEqual(beforeA.Rank,legacyRead.Rank,"Logical duplicate exists outside the explicitly selected Mongo document-index domain.");
            }
            async Task<UniqueIndexHolon> Duplicate(string label,bool sameCanonical)
            {
                var existing=(await Read(second.Id,access)).Single();existing.Description="must-rollback-"+label;
                existing.IsNewHolon=false;existing.Version++;existing.VersionId=Guid.NewGuid();
                var duplicate=New(sameCanonical?first.Name:prefix+"_duplicate_metadata",sameCanonical?"new-value":"alpha",sameCanonical?99:42);
                duplicate.MetaData??=new Dictionary<string,object>();duplicate.MetaData["unique_label"]=duplicate.Label!;duplicate.MetaData["unique_rank"]=duplicate.Rank;
                var request=new ConditionalHolonUnitOfWorkRequest(new ConditionalHolonWrite(Guid.NewGuid(),actor,authority,
                    new[]{new HolonWriteCondition(existing.Id,revisionB),new HolonWriteCondition(duplicate.Id,null)}),
                    new[]{new ConditionalHolonUnitOfWorkEntry(existing,ConditionalHolonOperation.Save),new ConditionalHolonUnitOfWorkEntry(duplicate,ConditionalHolonOperation.Save)});
                var opened=await CosmicNativeTransaction.BeginAsync(manager,adapter,access);Assert.IsFalse(opened.IsError,opened.Message+opened.Exception);
                await using(var transaction=opened.Result)
                {
                    var rejected=await Timed("unique-reject-"+label,()=>transaction.StageAsync(request));
                    Assert.IsTrue(rejected.IsError);Assert.IsFalse(rejected.IsSaved);Assert.AreEqual(CosmicNativeTransactionState.Faulted,transaction.State);
                    Assert.IsTrue((await transaction.CommitAsync()).IsError,"A native conflict cannot be retried or committed implicitly.");
                    var rollback=await Timed("unique-rollback-"+label,()=>transaction.RollbackAsync());Assert.IsFalse(rollback.IsError,rollback.Message+rollback.Exception);
                }
                Assert.IsTrue(duplicate.IsNewHolon);Assert.IsFalse(CosmicConcurrency.GetProviderRevisionId(duplicate,authority).HasValue);
                Assert.AreEqual(0,(await Read(duplicate.Id,access)).Count);
                var unchanged=(await Read(second.Id,access)).Single();Assert.AreEqual(beforeB.Description,unchanged.Description);
                Assert.AreEqual(revisionB,CosmicConcurrency.GetProviderRevisionId(unchanged,authority));return duplicate;
            }
            await Duplicate("canonical",true);retry=await Duplicate("metadata",false);
            var foreign=CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result;
            Assert.AreEqual(0,(await Timed("unique-foreign-hidden",()=>Read(first.Id,foreign))).Count);
            var forbidden=(await Read(second.Id,access)).Single();
            Assert.IsFalse(await manager.AllowsAsync(forbidden,foreign.ActorId,HolonPermission.Write));
            var foreignSessionResult=CosmicSession.Create(manager,adapter,foreign,model);
            Assert.IsFalse(foreignSessionResult.IsError,foreignSessionResult.Message+foreignSessionResult.Exception);
            await using(var session=foreignSessionResult.Result)
            {
                var attached=session.Attach(forbidden);
                Assert.IsFalse(attached.IsError,attached.Message+attached.Exception);
                var begun=await session.BeginTransactionAsync();
                Assert.IsFalse(begun.IsError,begun.Message+begun.Exception);
                forbidden.Description="foreign";
                var denied=await Timed("unique-foreign-denied",()=>session.SaveChangesAsync(
                    new CosmicWriteOptions(Guid.NewGuid(),new Dictionary<Guid,Guid?>{{second.Id,revisionB}})));
                Assert.IsTrue(denied.IsError,"Owned SaveChanges must deny the foreign actor: "+denied.ErrorCode+" "+denied.Message+denied.Exception);
                Assert.IsFalse(denied.IsSaved,"Denied owned save must not acknowledge a native write.");
                Assert.IsFalse(denied.HasAnyHolonsChanged,"Denied owned save must not report committed changes.");
                var rolledBack=await session.RollbackTransactionAsync();
                Assert.IsFalse(rolledBack.IsError,"Foreign owner rollback: "+rolledBack.ErrorCode+" "+rolledBack.Message+rolledBack.Exception);
            }
            foreach(var declaration in new[]{metadata,canonical})
            {
                var label=declaration.Name;var dropped=await Timed("unique-drop-"+label,()=>schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Drop));
                Assert.IsFalse(dropped.IsError,dropped.Message+dropped.Exception);Assert.IsFalse(dropped.Result.Exists);Assert.IsTrue(dropped.Result.SchemaChanged);
                var absent=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect);Assert.IsFalse(absent.IsError,absent.Message+absent.Exception);Assert.IsFalse(absent.Result.Exists);
            }
            retry!.Name=first.Name;
            using(var writer=CosmicSession.Create(manager,adapter,access,model).Result)
            {
                Assert.IsFalse(writer.Add(retry).IsError);
                var saved=await Timed("unique-save-after-drop",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
                Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
            }
            var finalA=(await Timed("unique-final-A",()=>Read(first.Id,access))).Single();
            var finalB=(await Timed("unique-final-B",()=>Read(second.Id,access))).Single();
            Assert.AreEqual(revisionA,CosmicConcurrency.GetProviderRevisionId(finalA,authority));Assert.AreEqual(revisionB,CosmicConcurrency.GetProviderRevisionId(finalB,authority));
            Assert.AreEqual(beforeA.Description,finalA.Description);Assert.AreEqual(beforeB.Description,finalB.Description);
            Assert.AreEqual(1,(await Read(retry.Id,access)).Count);
            if(collection!=null)
            {
                var current=await collection.Find(new BsonDocument("HolonId",legacy!.Id.ToString("D"))).SingleAsync();Assert.IsTrue(current["MetaData"].IsBsonArray);
                CollectionAssert.AreEqual(legacyBytes!,new BsonDocument("metadata",current["MetaData"]).ToBson());
            }
        }
        finally
        {
            foreach(var declaration in new[]{metadata,canonical})
            {
                var current=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect);Assert.IsFalse(current.IsError,current.Message+current.Exception);
                if(current.Result.Exists){var cleanup=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Drop);Assert.IsFalse(cleanup.IsError,cleanup.Message+cleanup.Exception);Assert.IsFalse(cleanup.Result.Exists);}
            }
        }
        var evidence=new Dictionary<string,bool>{["explicitNativeStoredDomainPolicy"]=true,["canonicalAndMappedNativeUniqueness"]=true,
            ["actualNativeConstraintCatalog"]=true,["compoundKeysAllowDistinctTuples"]=true,["nullOrMissingMetadataExcluded"]=true,
            ["duplicateStagesFaultAndRequireRollback"]=true,["failedBatchLeavesDataAndRevisionsUnchanged"]=true,
            ["foreignReadsAndWritesRemainDenied"]=true,["exactConstraintAndIndexCleanup"]=true,["duplicatesSaveOnlyAfterDrop"]=true,
            ["logicalFullCoverageNotClaimed"]=true};
        if(mongo!=null)evidence.Add("legacyMongoLogicalDuplicateExplicitlyExcludedAndPreserved",true);
        return new NativeFixtureJourneyProof(9,seed.Length+1,evidence);
    }
}

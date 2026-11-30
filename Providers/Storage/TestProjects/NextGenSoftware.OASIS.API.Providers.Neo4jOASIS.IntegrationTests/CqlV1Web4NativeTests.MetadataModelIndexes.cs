using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;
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
    public sealed class MetadataIndexHolon:Holon
    {
        public string Label {get;set;}="";
        public long Rank {get;set;}
        public bool? Enabled {get;set;}
        public decimal Unsupported {get;set;}
        public string Unmapped {get;set;}="";
    }
    public sealed class MetadataAlternateKindHolon:Holon {public long Label {get;set;}}
    private sealed class MetadataIndexSpecificationProbe:ICosmicNativeIndexSchemaProvider
    {
        public ProviderType NativeIndexProviderType {get;}
        public CosmicNativeIndexSpecification? Captured {get;private set;}
        public MetadataIndexSpecificationProbe(ProviderType provider){NativeIndexProviderType=provider;}
        public Task<OASISResult<CosmicNativeIndexReceipt>> ExecuteNativeModelIndexAsync(CosmicNativeIndexSpecification specification,
            CosmicNativeIndexOperation operation,CancellationToken cancellationToken=default)
        {
            Captured = specification;
            var receipt = Respond == null
                ? new OASISResult<CosmicNativeIndexReceipt>(new(specification, false, "Absent", false))
                : Respond(specification);
            return Task.FromResult(receipt);
        }

        public Func<CosmicNativeIndexSpecification, OASISResult<CosmicNativeIndexReceipt>>? Respond { get; set; }
    }
    private static CosmicModelBuilder MetadataIndexModel(bool includeBoolean=false)
    {
        var builder=new CosmicModelBuilder();
        builder.Entity<MetadataIndexHolon>().Property(row=>row.Label).HasMetadataKey("metadata_label");
        builder.Entity<MetadataIndexHolon>().Property(row=>row.Rank).HasMetadataKey("metadata_rank");
        if(includeBoolean)
        {
            builder.Entity<MetadataIndexHolon>().Property(row=>row.Enabled).HasMetadataKey("metadata_enabled");
            builder.Entity<MetadataIndexHolon>().HasIndex("mapped_scalar_index",row=>row.Label,row=>row.Rank,row=>row.Enabled);
        }
        else builder.Entity<MetadataIndexHolon>().HasIndex("mapped_scalar_index",row=>row.Label,row=>row.Rank);
        return builder;
    }
    [TestMethod]
    public async Task MetadataModelIndexesFreezeAliasesTypesAndRefuseUnsupportedBindings()
    {
        var builder=MetadataIndexModel(true);var first=builder.Build();Assert.IsFalse(first.IsError,first.Message+first.Exception);
        var fields=first.Result.Indexes.Single().Bindings;
        CollectionAssert.AreEqual(new[]{"metadata_label","metadata_rank","metadata_enabled"},fields.Select(field=>field.StorageName).ToArray());
        CollectionAssert.AreEqual(new[]{CosmicModelIndexFieldKind.String,CosmicModelIndexFieldKind.Int64,CosmicModelIndexFieldKind.Boolean},fields.Select(field=>field.Kind).ToArray());
        Assert.IsTrue(fields.All(field=>field.IsMetadata));Assert.AreEqual(typeof(bool?),fields[2].ValueType);
        builder.Entity<MetadataIndexHolon>().Property(row=>row.Label).HasMetadataKey("metadata_label_next");
        var second=builder.Build();Assert.IsFalse(second.IsError,second.Message+second.Exception);
        Assert.AreEqual("metadata_label",first.Result.Indexes.Single().Bindings[0].StorageName);
        Assert.AreEqual("metadata_label_next",second.Result.Indexes.Single().Bindings[0].StorageName);
        var unsafeAlias=MetadataIndexModel();unsafeAlias.Entity<MetadataIndexHolon>().Property(row=>row.Label).HasMetadataKey("unsafe.alias");
        Assert.IsTrue(unsafeAlias.Build().IsError);
        var dollarAlias=MetadataIndexModel();dollarAlias.Entity<MetadataIndexHolon>().Property(row=>row.Label).HasMetadataKey("$metadata_label");
        Assert.IsTrue(dollarAlias.Build().IsError);
        var ordinary=new CosmicModelBuilder();ordinary.Entity<MetadataIndexHolon>().Property(row=>row.Label).HasMetadataKey("$raw.name");
        Assert.IsFalse(ordinary.Build().IsError,"Literal dot/dollar aliases remain valid for ordinary model queries; only this index profile refuses them.");
        Assert.ThrowsException<ArgumentException>(()=>builder.Entity<MetadataIndexHolon>().HasIndex("unmapped",row=>row.Unmapped));
        builder.Entity<MetadataIndexHolon>().Property(row=>row.Unsupported).HasMetadataKey("unsupported_decimal");
        Assert.ThrowsException<ArgumentException>(()=>builder.Entity<MetadataIndexHolon>().HasIndex("unsupported",row=>row.Unsupported));
        var stringBuilder=new CosmicModelBuilder();stringBuilder.Entity<MetadataIndexHolon>().Property(row=>row.Label).HasMetadataKey("metadata_label");
        stringBuilder.Entity<MetadataIndexHolon>().HasIndex("single",row=>row.Label);var stringModel=stringBuilder.Build().Result;
        var longBuilder=new CosmicModelBuilder();longBuilder.Entity<MetadataAlternateKindHolon>().Property(row=>row.Label).HasMetadataKey("metadata_label");
        longBuilder.Entity<MetadataAlternateKindHolon>().HasIndex("single",row=>row.Label);var longModel=longBuilder.Build().Result;
        foreach(var provider in new[]{ProviderType.MongoDBOASIS,ProviderType.SQLLiteDBOASIS,ProviderType.Neo4jOASIS})
        {
            var probe=new MetadataIndexSpecificationProbe(provider);
            Assert.IsFalse((await new CosmicNativeIndexOperator(stringModel,probe,new IndexHostAdmission(true))
                .ExecuteAsync(stringModel.Indexes.Single(),CosmicNativeIndexOperation.Inspect)).IsError);
            var stringSpec=probe.Captured!;
            Assert.IsFalse((await new CosmicNativeIndexOperator(longModel,probe,new IndexHostAdmission(true))
                .ExecuteAsync(longModel.Indexes.Single(),CosmicNativeIndexOperation.Inspect)).IsError);
            var longSpec=probe.Captured!;
            if(provider==ProviderType.Neo4jOASIS)
            {
                CollectionAssert.AreEqual(stringSpec.Fields.ToArray(),longSpec.Fields.ToArray());
                Assert.AreEqual(stringSpec.NativeName,longSpec.NativeName,"One physical kind/value range index is shared across CLR kinds.");
            }
            else Assert.AreNotEqual(stringSpec.NativeName,longSpec.NativeName,"Typed Mongo/SQLite domain filters are different physical definitions.");
        }
    }
    [TestMethod]
    public async Task NativeIndexOperatorRejectsUnboundOrContradictoryReceipts()
    {
        var model = MetadataIndexModel().Build().Result;
        var index = model.Indexes.Single();
        var probe = new MetadataIndexSpecificationProbe(ProviderType.SQLLiteDBOASIS);
        var schema = new CosmicNativeIndexOperator(model, probe, new IndexHostAdmission(true));

        var present = await schema.ExecuteAsync(index, CosmicNativeIndexOperation.Inspect);
        Assert.IsFalse(present.IsError, present.Message);
        var earlier = present.Result;
        probe.Respond = _ => new OASISResult<CosmicNativeIndexReceipt>(earlier);
        Assert.AreEqual("COSMIC_MODEL_INDEX_RECEIPT_INVALID",
            (await schema.ExecuteAsync(index, CosmicNativeIndexOperation.Inspect)).ErrorCode);

        probe.Respond = spec => new OASISResult<CosmicNativeIndexReceipt>(new(spec, true, "Present", true));
        Assert.AreEqual("COSMIC_MODEL_INDEX_RECEIPT_INVALID",
            (await schema.ExecuteAsync(index, CosmicNativeIndexOperation.Inspect)).ErrorCode);
        Assert.AreEqual("COSMIC_MODEL_INDEX_RECEIPT_INVALID",
            (await schema.ExecuteAsync(index, CosmicNativeIndexOperation.Drop)).ErrorCode);
        Assert.IsFalse((await schema.ExecuteAsync(index, CosmicNativeIndexOperation.Create)).IsError);

        probe.Respond = spec => new OASISResult<CosmicNativeIndexReceipt>(new(spec, false, "Absent", false));
        Assert.AreEqual("COSMIC_MODEL_INDEX_RECEIPT_INVALID",
            (await schema.ExecuteAsync(index, CosmicNativeIndexOperation.Create)).ErrorCode);
        Assert.IsFalse((await schema.ExecuteAsync(index, CosmicNativeIndexOperation.Drop)).IsError);
    }

    [TestMethod]
    public async Task NativeIndexPlanReportsConfirmedPrefixWhenAnAdditionFails()
    {
        var before = new CosmicModelBuilder();
        before.Entity<Holon>();
        var after = new CosmicModelBuilder();
        after.Entity<Holon>().HasIndex("name_index", row => row.Name);
        after.Entity<Holon>().HasIndex("description_index", row => row.Description);
        var plan = CosmicNativeIndexMigrationPlan.Compare(before.Build().Result, after.Build().Result, ProviderType.SQLLiteDBOASIS);
        var planned = plan.Additions.Select(index => index.NativeName).ToArray();
        Assert.AreEqual(2, planned.Length);

        var created = new HashSet<string>(StringComparer.Ordinal);
        var attempted = new List<string>();
        var failSecond = true;
        var probe = new MetadataIndexSpecificationProbe(ProviderType.SQLLiteDBOASIS)
        {
            Respond = spec =>
            {
                attempted.Add(spec.NativeName);
                if (failSecond && spec.NativeName == planned[1])
                    return new OASISResult<CosmicNativeIndexReceipt>
                    {
                        IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_MODEL_INDEX_FAILED"
                    };
                return new OASISResult<CosmicNativeIndexReceipt>(
                    new(spec, true, "Present", created.Add(spec.NativeName)));
            }
        };

        var admitted = new IndexHostAdmission(true);
        var partial = await plan.ApplyAdditionsAsync(plan.PlanFingerprint, probe, admitted);
        Assert.IsTrue(partial.IsError);
        Assert.AreEqual("COSMIC_MODEL_INDEX_FAILED", partial.ErrorCode);
        Assert.AreEqual(plan.PlanFingerprint, partial.Result.PlanFingerprint);
        Assert.AreEqual(planned[0], partial.Result.Confirmed.Single().Specification.NativeName);
        Assert.AreEqual(planned[1], partial.Result.UnconfirmedNativeName);
        CollectionAssert.AreEqual(planned, attempted.ToArray());

        failSecond = false;
        attempted.Clear();
        var resumed = await plan.ApplyAdditionsAsync(plan.PlanFingerprint, probe, admitted);
        Assert.IsFalse(resumed.IsError, resumed.Message);
        Assert.IsNull(resumed.Result.UnconfirmedNativeName);
        Assert.IsFalse(resumed.Result.Confirmed[0].SchemaChanged);
        Assert.IsTrue(resumed.Result.Confirmed[1].SchemaChanged);
        CollectionAssert.AreEqual(planned, attempted.ToArray());
    }

    [TestMethod]
    public void PhysicalIndexDeploymentRestoresExactPendingAttemptWithoutCreditingAnUncertainOutcome()
    {
        var before = new CosmicModelBuilder();
        before.Entity<Holon>();
        var after = new CosmicModelBuilder();
        after.Entity<Holon>().HasIndex("name_index", row => row.Name);
        after.Entity<Holon>().HasIndex("description_index", row => row.Description);
        var plan = CosmicNativeIndexMigrationPlan.Compare(before.Build().Result, after.Build().Result,
            ProviderType.SQLLiteDBOASIS);
        var specifications = plan.Additions;
        var names = specifications.Select(index => index.NativeName).ToArray();
        var deployment = Guid.NewGuid();
        var store = Guid.NewGuid();
        var attempt = Guid.NewGuid();
        var pending = CosmicPhysicalIndexDeploymentCheckpoint.Begin(deployment, store, plan,
            CosmicNativeIndexOperation.Create, names).RecordIntent(attempt);
        var restored = CosmicPhysicalIndexDeploymentCheckpoint.Restore(pending.Capture(), deployment, store, plan);
        Assert.AreEqual(attempt, restored.PendingAttemptId.Value);
        Assert.AreEqual(names[0], restored.PendingNativeName);
        Assert.AreEqual(1L, restored.Revision);
        Assert.ThrowsException<ArgumentException>(() =>
            CosmicPhysicalIndexDeploymentCheckpoint.Restore(pending.Capture(), deployment, Guid.NewGuid(), plan));
        Assert.ThrowsException<InvalidOperationException>(() => restored.RecordIntent(Guid.NewGuid()));
        Assert.ThrowsException<InvalidOperationException>(() => restored.Reconcile(attempt,
            new CosmicNativeIndexReceipt(specifications[1], true, "Present", false)));
        Assert.ThrowsException<InvalidOperationException>(() => restored.Reconcile(attempt,
            new CosmicNativeIndexReceipt(specifications[0], true, "Present", true)));
        Assert.AreSame(restored, restored.Reconcile(attempt,
            new CosmicNativeIndexReceipt(specifications[0], false, "Absent", false)));

        var reconciled = restored.Reconcile(attempt,
            new CosmicNativeIndexReceipt(specifications[0], true, "Present", false));
        Assert.IsFalse(reconciled.PendingAttemptId.HasValue);
        Assert.AreEqual(1, reconciled.ConfirmedCount);
        Assert.AreEqual(CosmicPhysicalIndexDeploymentEvidence.CatalogObservation, reconciled.Evidence[0]);

        var nextAttempt = Guid.NewGuid();
        var completed = reconciled.RecordIntent(nextAttempt).Acknowledge(nextAttempt,
            new CosmicNativeIndexReceipt(specifications[1], true, "Present", true));
        Assert.IsTrue(completed.Complete);
        Assert.AreEqual(CosmicPhysicalIndexDeploymentEvidence.NativeAcknowledgment, completed.Evidence[1]);
        Assert.AreEqual(4L, completed.Revision);
        var malformed = completed.Capture();
        malformed["revision"] = "3";
        Assert.ThrowsException<ArgumentException>(() =>
            CosmicPhysicalIndexDeploymentCheckpoint.Restore(malformed, deployment, store, plan));
    }

    [TestMethod]
    public async Task NativeIndexPlanRefusesEveryDropWhenOneReviewedIndexIsRetained()
    {
        var before = new CosmicModelBuilder();
        before.Entity<Holon>().HasIndex("name_index", row => row.Name);
        before.Entity<Holon>().HasIndex("description_index", row => row.Description);
        var after = new CosmicModelBuilder();
        after.Entity<Holon>();
        var retained = new CosmicModelBuilder();
        retained.Entity<Holon>().HasIndex("retained_name_index", row => row.Name);
        var retainedModel = retained.Build().Result;
        var providerType = ProviderType.SQLLiteDBOASIS;
        var plan = CosmicNativeIndexMigrationPlan.Compare(before.Build().Result, after.Build().Result, providerType);
        var names = plan.RetirementCandidates.Select(index => index.NativeName).ToArray();
        var admitted = new IndexHostAdmission(true);
        var probe = new MetadataIndexSpecificationProbe(providerType);
        var refused = await plan.ApplyRetirementsAsync(plan.PlanFingerprint, names, new[] { retainedModel }, probe, admitted);
        Assert.AreEqual("COSMIC_MODEL_INDEX_MIGRATION_RETAINED", refused.ErrorCode);
        Assert.AreEqual(0, admitted.Calls);
        Assert.IsNull(probe.Captured);

        var duplicate = await plan.ApplyRetirementsAsync(plan.PlanFingerprint, new[] { names[0], names[0] },
            Array.Empty<CosmicModel>(), probe, admitted);
        Assert.AreEqual("COSMIC_MODEL_INDEX_MIGRATION_INVALID", duplicate.ErrorCode);
        Assert.AreEqual(0, admitted.Calls);
        Assert.IsNull(probe.Captured);

        var reviewed = names[1];
        probe.Respond = spec => new OASISResult<CosmicNativeIndexReceipt>(new(spec, false, "Absent", true));
        var completed = await plan.ApplyRetirementsAsync(plan.PlanFingerprint, new[] { reviewed },
            Array.Empty<CosmicModel>(), probe, admitted);
        Assert.IsFalse(completed.IsError, completed.Message);
        Assert.AreEqual(1, admitted.Calls);
        Assert.AreEqual(reviewed, completed.Result.Confirmed.Single().Specification.NativeName);
        Assert.IsNull(completed.Result.UnconfirmedNativeName);
    }

    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeMappedMetadataIndexesPreserveTypedRowsAndLegacyEncoding(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyMetadataModelIndexes,
            nativeJourneySuffix:"-metadata-model-index-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyMetadataModelIndexes(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();
        var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var built=MetadataIndexModel().Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);var model=built.Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var clock=Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}}
        using var writer=CosmicSession.Create(manager,adapter,access,model).Result;
        MetadataIndexHolon Row(string label)
        {
            var row=new MetadataIndexHolon{Id=Guid.NewGuid(),Name="metadata index "+label,Label=label,Rank=42L,
                CreatedByAvatarId=actor,CreatedDate=DateTime.UtcNow,IsActive=true,IsPublic=false,IsNewHolon=true};
            owned.Add(row.Id);Assert.IsFalse(writer.Add(row).IsError);return row;
        }
        var canonical=Row("compound");var mongo=provider as MongoProvider;var legacy=mongo==null?null:Row("legacy");
        var save=await Timed("metadata-save",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(save.IsError,save.Message+save.Exception);Assert.IsTrue(save.IsSaved);
        Assert.AreEqual("compound",canonical.MetaData["metadata_label"]);Assert.AreEqual(42L,Convert.ToInt64(canonical.MetaData["metadata_rank"]));
        byte[]? legacyBefore=null;
        IMongoCollection<BsonDocument>? collection=null;
        if(mongo!=null)
        {
            // One owned logical-equivalent encoding fixture. New writes still use the unchanged BSON-document serializer.
            collection=mongo.Database.MongoDB.GetCollection<BsonDocument>("Holon");
            var filter=new BsonDocument("HolonId",legacy!.Id.ToString("D"));
            var document=await collection.Find(filter).SingleAsync();Assert.IsTrue(document["MetaData"].IsBsonDocument);
            var array=new BsonArray(document["MetaData"].AsBsonDocument.Elements.Select(item=>new BsonArray{item.Name,item.Value}));
            var encoded=await collection.UpdateOneAsync(filter,Builders<BsonDocument>.Update.Set("MetaData",array));
            Assert.AreEqual(1L,encoded.MatchedCount);Assert.AreEqual(1L,encoded.ModifiedCount);
            var current=await collection.Find(filter).SingleAsync();Assert.IsTrue(current["MetaData"].IsBsonArray);
            legacyBefore=new BsonDocument("metadata",current["MetaData"]).ToBson();
        }
        var canonicalId=canonical.Id;var legacyId=legacy?.Id??Guid.Empty;
        async Task<IReadOnlyList<MetadataIndexHolon>> Read(CosmicQueryReadAccess policy)
        {
            using var reader=CosmicSession.Create(manager,adapter,policy,model).Result;
            var query=reader.Query<MetadataIndexHolon>();Assert.IsFalse(query.IsError,query.Message);
            var selected=query.Result.Where(row=>(row.Id==canonicalId||row.Id==legacyId)&&row.Rank==42L
                &&(row.Label=="compound"||row.Label=="legacy"));
            Assert.IsFalse(selected.IsError,selected.Message);
            var rows=await reader.ReadAsync(selected.Result,trackResults:false);Assert.IsFalse(rows.IsError,rows.Message+rows.Exception);
            return rows.Result;
        }
        var before=await Timed("metadata-owner-before",()=>Read(access));Assert.AreEqual(mongo==null?1:2,before.Count);
        var revisions=before.ToDictionary(row=>row.Id,row=>CosmicConcurrency.GetProviderRevisionId(row,authority));
        Assert.IsTrue(revisions.Values.All(value=>value.HasValue));
        var foreign=CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result;
        Assert.AreEqual(0,(await Timed("metadata-foreign-before",()=>Read(foreign))).Count);
        var schema=new CosmicNativeIndexOperator(model,(ICosmicNativeIndexSchemaProvider)provider,new IndexHostAdmission(true));
        var declaration=model.Indexes.Single();
        try
        {
            var absent=await Timed("metadata-index-before",()=>schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect));
            Assert.IsFalse(absent.IsError,absent.Message+absent.Exception);Assert.IsFalse(absent.Result.Exists);
            var create=await Timed("metadata-create",()=>schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Create));
            Assert.IsFalse(create.IsError,create.Message+create.Exception);Assert.IsTrue(create.Result.Exists);Assert.IsTrue(create.Result.SchemaChanged);
            Assert.IsTrue(create.Result.Specification.HasMetadata);Assert.IsFalse(create.Result.Specification.OptimizerUsageProven);
            CollectionAssert.AreEqual(new[]{"metadata_label","metadata_rank"},create.Result.Specification.Bindings.Select(field=>field.StorageName).ToArray());
            var inspected=await Timed("metadata-inspect",()=>schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect));
            Assert.IsFalse(inspected.IsError,inspected.Message+inspected.Exception);Assert.IsTrue(inspected.Result.Exists);
            var after=await Timed("metadata-owner-after",()=>Read(access));Assert.AreEqual(before.Count,after.Count);
            foreach(var row in after)
            {
                Assert.AreEqual(revisions[row.Id],CosmicConcurrency.GetProviderRevisionId(row,authority));
                Assert.AreEqual(42L,row.Rank);Assert.IsTrue(row.Label is "compound" or "legacy");
            }
            Assert.AreEqual(CosmicEntityState.Unchanged,writer.State(canonical).Result);
            Assert.AreEqual(0,(await Timed("metadata-foreign-after",()=>Read(foreign))).Count);
            var drop=await Timed("metadata-drop",()=>schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Drop));
            Assert.IsFalse(drop.IsError,drop.Message+drop.Exception);Assert.IsFalse(drop.Result.Exists);
            var removed=await Timed("metadata-index-removed",()=>schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect));
            Assert.IsFalse(removed.IsError,removed.Message+removed.Exception);Assert.IsFalse(removed.Result.Exists);
            if(collection!=null)
            {
                var current=await collection.Find(new BsonDocument("HolonId",legacy!.Id.ToString("D"))).SingleAsync();
                Assert.IsTrue(current["MetaData"].IsBsonArray);
                CollectionAssert.AreEqual(legacyBefore!,new BsonDocument("metadata",current["MetaData"]).ToBson());
            }
        }
        finally
        {
            var current=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Inspect);Assert.IsFalse(current.IsError,current.Message+current.Exception);
            if(current.Result.Exists){var cleanup=await schema.ExecuteAsync(declaration,CosmicNativeIndexOperation.Drop);Assert.IsFalse(cleanup.IsError,cleanup.Message+cleanup.Exception);Assert.IsFalse(cleanup.Result.Exists);}
        }
        var evidence=new Dictionary<string,bool>{["immutableMappedAliasAndTypeBinding"]=true,["realCompoundMetadataIndexCatalog"]=true,
            ["normalMappedSessionSaveAndNativeRead"]=true,["exactOwnedIndexRemoved"]=true,["persistentRevisionAndSessionStateUnchanged"]=true,
            ["actorVisibilityUnchanged"]=true,["existingStoredOperandsReused"]=true,["optimizerUsageNotClaimed"]=true};
        if(mongo!=null)evidence.Add("legacyMongoArrayEncodingReadAndPreserved",true);
        return new NativeFixtureJourneyProof(6,mongo==null?1:2,evidence);
    }
}

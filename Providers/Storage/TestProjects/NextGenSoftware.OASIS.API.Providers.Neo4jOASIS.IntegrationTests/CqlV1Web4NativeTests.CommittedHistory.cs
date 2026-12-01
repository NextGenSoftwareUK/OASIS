using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Security;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    /// <summary>Local fixture key ring: a retired key stays resolvable unless explicitly withheld.</summary>
    private sealed class HistoryKeyRing:IHolonMetadataKeyResolver
    {
        private readonly Dictionary<string,byte> keys;
        public HistoryKeyRing(params (string Id,byte Fill)[] entries){keys=entries.ToDictionary(entry=>entry.Id,entry=>entry.Fill,StringComparer.Ordinal);}
        public List<string> Requested {get;}=new();
        public OASISResult<HolonMetadataKeyMaterial> ResolveKey(HolonMetadataKeyRequest request)
        {
            lock(Requested)Requested.Add(request.KeyId);
            return keys.TryGetValue(request.KeyId,out var fill)
                ?new(new HolonMetadataKeyMaterial(Enumerable.Repeat(fill,32).ToArray()))
                :new(){IsError=true,ErrorCount=1,ErrorCode="FIXTURE_KEY_WITHHELD",Message="The retired key is not in this ring."};
        }
    }

    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task CommittedHistoryValuesAuthorizationKeysRetentionAndDiagnostics(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,
            nativeJourney:VerifyCommittedHistoryJourney,nativeJourneySuffix:"-committed-history-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyCommittedHistoryJourney(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);
        var owner=Guid.NewGuid();var reader=Guid.NewGuid();var foreign=Guid.NewGuid();
        var ownerAccess=CosmicQueryReadAccess.OwnerOrPublic(owner).Result;
        var readerAccess=CosmicQueryReadAccess.OwnerPublicOrShared(reader,Array.Empty<Guid>()).Result;
        var foreignAccess=CosmicQueryReadAccess.OwnerOrPublic(foreign).Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var watch=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,watch.ElapsedMilliseconds);}}
        void Ok<T>(OASISResult<T> result,string step){Assert.IsFalse(result.IsError,step+": "+result.ErrorCode+": "+result.Message+result.Exception);}
        void Refused<T>(OASISResult<T> result,string code,string step){Assert.IsTrue(result.IsError,step+" must be refused.");Assert.AreEqual(code,result.ErrorCode,step+": "+result.Message);}
        var checks=0;var writes=0;
        const string Context="x08-committed-history",KeyOne="x08-key-v1",KeyTwo="x08-key-v2";
        var queryable=new[]{HolonPermissions.MetadataKey,HolonReadIndex.KeyFor(reader)};
        var ring=new HistoryKeyRing((KeyOne,(byte)41),(KeyTwo,(byte)42));
        var firstPolicy=new HolonMetadataEncryptionPolicy(Context,KeyOne,ring,queryable);
        var rotatedPolicy=new HolonMetadataEncryptionPolicy(Context,KeyTwo,ring,queryable);
        var withheld=new HolonMetadataEncryptionPolicy(Context,KeyTwo,new HistoryKeyRing((KeyTwo,(byte)42)),queryable);
        manager.MetadataEncryptionPolicy=firstPolicy;

        var versioned=(IOASISDBStorageProvider)provider;var hadHistory=versioned.IsVersionControlEnabled;
        versioned.IsVersionControlEnabled=true;
        try
        {
            void Permit(Holon row,Func<HolonPermissionSet.Builder,HolonPermissionSet.Builder> grants)
            {
                var encoded=HolonPermissionSet.Empty.With(grants).Encode();Ok(encoded,"permissions");
                row.MetaData[HolonPermissions.MetadataKey]=encoded.Result;HolonReadIndex.Rebuild(row);
            }
            var tag="x08-"+Guid.NewGuid().ToString("N").Substring(0,10);
            var row=new Holon{Id=Guid.NewGuid(),Name=tag+"-v1",Description="desc-v1",CreatedByAvatarId=owner,IsActive=true,IsPublic=false,IsNewHolon=true,
                MetaData=new Dictionary<string,object>{["secret"]="secret-v1",["note"]="note-v1"}};
            owned.Add(row.Id);
            // v1: the reader may read only the name and the secret.
            Permit(row,b=>b.SetField(HolonPermissionSet.Key(reader),"name",HolonPermission.Read).SetField(HolonPermissionSet.Key(reader),"metadata.secret",HolonPermission.Read));
            using var writer=CosmicSession.Create(manager,adapter,ownerAccess).Result;
            async Task Save(string step)
            {var saved=await Timed(step,()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));Ok(saved,step);writes++;}
            Assert.IsFalse(writer.Add(row).IsError);await Save("save-v1");
            // v2: whole-record read for the reader; every content field changes.
            row.Name=tag+"-v2";row.Description="desc-v2";row.MetaData["secret"]="secret-v2";
            Permit(row,b=>b.SetGrant(HolonPermissionSet.Key(reader),HolonPermission.Read));
            Assert.IsFalse(writer.Update(row).IsError);await Save("save-v2");
            // Key rotation: later saves encrypt under the new key; the retired key stays in the trusted ring.
            manager.MetadataEncryptionPolicy=rotatedPolicy;row.MetadataEncryptionOverride=rotatedPolicy;
            row.Description="desc-v3";row.MetaData["secret"]="secret-v3";
            Assert.IsFalse(writer.Update(row).IsError);await Save("save-v3");
            row.Name=tag+"-v4";Assert.IsFalse(writer.Update(row).IsError);await Save("save-v4");
            checks++;

            // Before/after stored values per save, decrypted under each version's own key.
            await using var ownerSession=CosmicSession.Create(manager,adapter,ownerAccess).Result;
            var history=await Timed("owner-history",()=>ownerSession.GetHistoryAsync<Holon>(row.Id));
            Ok(history,"owner history");
            Assert.AreEqual(authority,history.Result.Authority);Assert.AreEqual(4,history.Result.CurrentVersion);
            CollectionAssert.AreEqual(new[]{1,2,3,4},history.Result.Versions.Select(delta=>delta.Version).ToArray());
            CosmicHistoryValueChange Change(CosmicCommittedVersionDelta delta,string field)
                =>delta.Changes.SingleOrDefault(change=>string.Equals(change.Field,field,StringComparison.OrdinalIgnoreCase))
                  ??throw new AssertFailedException($"v{delta.Version} has no change for {field}: "+string.Join(",",delta.Changes.Select(change=>change.Field)));
            var v1=history.Result.Versions[0];var v2=history.Result.Versions[1];var v3=history.Result.Versions[2];var v4=history.Result.Versions[3];
            Assert.IsTrue(v1.IsCreation);Assert.IsFalse(Change(v1,"Name").BeforeExists);Assert.AreEqual($"\"{tag}-v1\"",Change(v1,"Name").AfterJson);
            Assert.AreEqual("\"secret-v1\"",Change(v1,"metadata.secret").AfterJson);
            Assert.AreEqual($"\"{tag}-v1\"",Change(v2,"Name").BeforeJson);Assert.AreEqual($"\"{tag}-v2\"",Change(v2,"Name").AfterJson);
            Assert.AreEqual("\"desc-v1\"",Change(v2,"Description").BeforeJson);Assert.AreEqual("\"desc-v2\"",Change(v2,"Description").AfterJson);
            Assert.AreEqual("\"secret-v1\"",Change(v2,"metadata.secret").BeforeJson);Assert.AreEqual("\"secret-v2\"",Change(v2,"metadata.secret").AfterJson);
            Assert.AreEqual("\"secret-v2\"",Change(v3,"metadata.secret").BeforeJson,"The v2 value encrypted under the retired key is decrypted.");
            Assert.AreEqual("\"secret-v3\"",Change(v3,"metadata.secret").AfterJson);
            Assert.IsFalse(v3.Changes.Any(change=>change.Field=="Name"),"An unchanged field is not a change.");
            Assert.AreEqual($"\"{tag}-v4\"",Change(v4,"Name").AfterJson);Assert.IsFalse(v4.Changes.Any(change=>change.Field=="metadata.secret"));
            Assert.IsFalse(history.Result.Versions.Any(delta=>delta.Changes.Any(change=>change.Field=="metadata.note")&&delta.Version>1),"note never changed after creation");
            var allValues=history.Result.Versions.SelectMany(delta=>delta.Changes).SelectMany(change=>new[]{change.BeforeJson,change.AfterJson}).Where(value=>value!=null).ToArray();
            Assert.IsFalse(allValues.Any(value=>value.Contains("oasis2:")||value.Contains("__oasis_enc__")),"Ciphertext is never returned as a value.");
            Assert.IsFalse(history.Result.Versions.SelectMany(delta=>delta.Changes).Any(change=>change.Path.Contains("__oasis_enc__")));
            Assert.AreEqual(KeyOne,v1.MetadataKeyId);Assert.AreEqual(KeyOne,v2.MetadataKeyId);Assert.AreEqual(KeyTwo,v3.MetadataKeyId);
            Assert.IsTrue(v4.MetadataKeyId==null||v4.MetadataKeyId==KeyTwo,"The current version is read through the ordinary (decrypting) read; its key reference is reported only when the read returns the stored envelope.");
            Assert.IsTrue(ring.Requested.Contains(KeyOne),"The retired key was resolved from the trusted ring.");
            var single=await Timed("owner-delta",()=>ownerSession.GetCommittedDeltaAsync<Holon>(row.Id,2));
            Ok(single,"single delta");Assert.AreEqual(2,single.Result.Version);Assert.AreEqual("\"desc-v2\"",Change(single.Result,"Description").AfterJson);
            checks++;
            var encryptedStored=await ownerSession.GetHistoryDiagnosticsAsync<Holon>(row.Id);Ok(encryptedStored,"diagnostics");
            Assert.IsTrue(encryptedStored.Result.Versions.Where(info=>!info.IsCurrent).All(info=>info.MetadataEncrypted),"Every archived version holds encrypted metadata natively.");
            checks++;

            // Field-level authorization: each value is visible only if the reader could read that field at its version.
            await using(var readerSession=CosmicSession.Create(manager,adapter,readerAccess).Result)
            {
                var seen=await Timed("reader-history",()=>readerSession.GetHistoryAsync<Holon>(row.Id));Ok(seen,"reader history");
                var r1=seen.Result.Versions[0];var r2=seen.Result.Versions[1];
                Assert.IsTrue(r1.Readable);
                Assert.AreEqual($"\"{tag}-v1\"",Change(r1,"Name").AfterJson);Assert.AreEqual("\"secret-v1\"",Change(r1,"metadata.secret").AfterJson);
                Assert.IsTrue(Change(r1,"Description").AfterRedacted);Assert.IsNull(Change(r1,"Description").AfterJson);
                Assert.IsTrue(Change(r1,"metadata.note").AfterRedacted);Assert.IsNull(Change(r1,"metadata.note").AfterJson);
                Assert.IsTrue(Change(r2,"Description").BeforeRedacted);Assert.IsNull(Change(r2,"Description").BeforeJson);
                Assert.AreEqual("\"desc-v2\"",Change(r2,"Description").AfterJson);
                Assert.AreEqual("\"secret-v1\"",Change(r2,"metadata.secret").BeforeJson);
                Assert.IsFalse(seen.Result.Versions.Skip(2).SelectMany(delta=>delta.Changes).Any(change=>change.BeforeRedacted||change.AfterRedacted));
                var strict=new CosmicHistoryReadOptions(refuseRedactedFields:true);
                Refused(await Timed("reader-strict",()=>readerSession.GetHistoryAsync<Holon>(row.Id,options:strict)),"COSMIC_HISTORY_FIELD_FORBIDDEN","strict reader history");
                Ok(await readerSession.GetCommittedDeltaAsync<Holon>(row.Id,3,strict),"strict reader v3");
                Refused(await Timed("reader-prune",()=>readerSession.PruneHistoryAsync<Holon>(row.Id,CosmicHistoryRetentionPolicy.Create(1).Result)),"COSMIC_HISTORY_PRUNE_FORBIDDEN","reader prune");
            }
            checks++;

            // A foreign actor is refused exactly as a current read: the record is not readable.
            await using(var foreignSession=CosmicSession.Create(manager,adapter,foreignAccess).Result)
            {
                Refused(await Timed("foreign-history",()=>foreignSession.GetHistoryAsync<Holon>(row.Id)),"COSMIC_HISTORY_NOT_FOUND","foreign history");
                Refused(await foreignSession.GetCommittedDeltaAsync<Holon>(row.Id,1),"COSMIC_HISTORY_NOT_FOUND","foreign delta");
                Refused(await foreignSession.GetHistoryDiagnosticsAsync<Holon>(row.Id),"COSMIC_HISTORY_NOT_FOUND","foreign diagnostics");
                Refused(await foreignSession.PruneHistoryAsync<Holon>(row.Id,CosmicHistoryRetentionPolicy.Create(1).Result),"COSMIC_HISTORY_NOT_FOUND","foreign prune");
            }
            checks++;

            // Old-key access: a ring without the retired key fails clearly for history that needs it, and succeeds for the rest.
            var noOldKey=new CosmicHistoryReadOptions(withheld);
            var denied=await Timed("withheld-history",()=>ownerSession.GetHistoryAsync<Holon>(row.Id,options:noOldKey));
            Refused(denied,"COSMIC_HISTORY_KEY_UNAVAILABLE","withheld old key");
            StringAssert.Contains(denied.Message,KeyOne);Assert.IsNull(denied.Result);
            Refused(await ownerSession.GetCommittedDeltaAsync<Holon>(row.Id,3,noOldKey),"COSMIC_HISTORY_KEY_UNAVAILABLE","v3 needs the v2 value under the retired key");
            var newerOnly=await Timed("withheld-new-key-delta",()=>ownerSession.GetCommittedDeltaAsync<Holon>(row.Id,4,noOldKey));
            Ok(newerOnly,"v4 needs only the current key");Assert.AreEqual($"\"{tag}-v4\"",Change(newerOnly.Result,"Name").AfterJson);
            checks++;

            // Tooling: versions, sizes, key references and retention state, without values.
            Refused(CosmicHistoryRetentionPolicy.Create(),"COSMIC_HISTORY_RETENTION_INVALID","empty policy");
            Refused(CosmicHistoryRetentionPolicy.Create(0),"COSMIC_HISTORY_RETENTION_INVALID","zero keep");
            var keepThree=CosmicHistoryRetentionPolicy.Create(keepLastVersions:3).Result;
            var listed=await Timed("diagnostics",()=>ownerSession.GetHistoryDiagnosticsAsync<Holon>(row.Id,keepThree));Ok(listed,"diagnostics");
            CollectionAssert.AreEqual(new[]{1,2,3,4},listed.Result.Versions.Select(info=>info.Version).ToArray());
            Assert.IsTrue(listed.Result.Versions.Last().IsCurrent);Assert.AreEqual(3,listed.Result.ArchivedCount);
            Assert.IsTrue(listed.Result.Versions.All(info=>info.CanonicalBytes>0));Assert.IsTrue(listed.Result.ArchivedCanonicalBytes>0);
            CollectionAssert.AreEquivalent(new[]{KeyOne,KeyTwo},listed.Result.KeyIds.ToArray());
            CollectionAssert.AreEqual(new[]{1},listed.Result.PrunableVersions.ToArray());Assert.AreEqual(0,listed.Result.MissingVersions.Count);
            checks++;

            // Retention: undeclared is refused; a declared policy prunes natively, keeps current and reports what went.
            Refused(await ownerSession.PruneHistoryAsync<Holon>(row.Id),"COSMIC_HISTORY_RETENTION_UNDECLARED","undeclared prune");
            ownerSession.HistoryRetention=keepThree;
            var pruned=await Timed("prune-keep-three",()=>ownerSession.PruneHistoryAsync<Holon>(row.Id));Ok(pruned,"prune keep three");
            CollectionAssert.AreEqual(new[]{1},pruned.Result.PrunedVersions.ToArray());CollectionAssert.AreEqual(new[]{2,3,4},pruned.Result.RetainedVersions.ToArray());
            Assert.IsTrue(pruned.Result.PrunedNativeBytes>0);Assert.AreEqual(4,pruned.Result.CurrentVersion);
            var again=await ownerSession.PruneHistoryAsync<Holon>(row.Id);Ok(again,"idempotent prune");Assert.AreEqual(0,again.Result.PrunedVersions.Count);
            var afterPrune=await ownerSession.GetHistoryDiagnosticsAsync<Holon>(row.Id);Ok(afterPrune,"diagnostics after prune");
            CollectionAssert.AreEqual(new[]{1},afterPrune.Result.MissingVersions.ToArray());Assert.AreEqual(2,afterPrune.Result.OldestRetainedVersion);
            var remaining=await ownerSession.GetHistoryAsync<Holon>(row.Id);Ok(remaining,"history after prune");
            CollectionAssert.AreEqual(new[]{2,3,4},remaining.Result.Versions.Select(delta=>delta.Version).ToArray());
            Assert.IsFalse(remaining.Result.Versions[0].PreviousVersionRetained);Assert.AreEqual(0,remaining.Result.Versions[0].Changes.Count,"No before values are inferred for a pruned predecessor.");
            Refused(await ownerSession.GetCommittedDeltaAsync<Holon>(row.Id,1),"COSMIC_HISTORY_VERSION_UNAVAILABLE","pruned delta");
            // The record stays writable after a prune; then a maximum-age policy prunes every archived version but never the current one.
            await Task.Delay(1500);
            row.Description="desc-v5";Assert.IsFalse(writer.Update(row).IsError);await Save("save-v5");
            var aged=await Timed("prune-age",()=>ownerSession.PruneHistoryAsync<Holon>(row.Id,CosmicHistoryRetentionPolicy.Create(maximumAge:TimeSpan.FromSeconds(1)).Result));
            Ok(aged,"age prune");
            CollectionAssert.AreEqual(new[]{2,3,4},aged.Result.PrunedVersions.ToArray());CollectionAssert.AreEqual(new[]{5},aged.Result.RetainedVersions.ToArray());
            await using(var check=CosmicSession.Create(manager,adapter,ownerAccess).Result)
            {
                var current=await check.GetHistoryDiagnosticsAsync<Holon>(row.Id);Ok(current,"diagnostics after age prune");
                Assert.AreEqual(5,current.Result.CurrentVersion);Assert.AreEqual(0,current.Result.ArchivedCount);
                CollectionAssert.AreEqual(new[]{5},current.Result.Versions.Select(info=>info.Version).ToArray());
                var latest=await check.GetCommittedDeltaAsync<Holon>(row.Id,5);Ok(latest,"current delta");Assert.IsFalse(latest.Result.PreviousVersionRetained);
            }
            checks++;
        }
        finally{versioned.IsVersionControlEnabled=hadHistory;}
        return new NativeFixtureJourneyProof(checks,writes,new Dictionary<string,bool>{
            ["historyValuesVerified"]=true,["historyFieldRedactionVerified"]=true,["historyFieldRefusalVerified"]=true,
            ["historyForeignRefusalVerified"]=true,["historyDecryptionVerified"]=true,["historyOldKeyVerified"]=true,
            ["historyWithheldKeyVerified"]=true,["historyRetentionPruneVerified"]=true,["historyDiagnosticsVerified"]=true});
    }
}

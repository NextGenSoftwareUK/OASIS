using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using System.Security.Cryptography;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests;

[TestClass]
public sealed class MongoNativeHolonHistoryTests
{
    private static BsonDocument Document(Guid id,int version,string name,BsonValue key=null)
    {
        _=new MongoDBOASIS("mongodb://127.0.0.1:1","history-codec-no-io");
        var record=DataHelper.ConvertOASISHolonToMongoEntity(new Holon{Id=id,Version=version,VersionId=Guid.NewGuid(),Name=name});
        record.Id=ObjectId.GenerateNewId().ToString();
        var document=record.ToBsonDocument();
        if(key!=null)document["_id"]=key;
        return document;
    }

    // A replacement always shares the observed record's native identity.
    private static BsonDocument Next(BsonDocument observed,int version,string name)
        =>Document(observed["HolonId"].IsString?Guid.Parse(observed["HolonId"].AsString):observed["HolonId"].AsGuid,version,name,observed["_id"]);

    private static BsonDocument Pending(BsonDocument replacement)=>MongoHolonVersionStore.TakePending(replacement);

    [TestMethod]
    public void StageWritesDetachedCanonicalVersionRecordWithoutChangingObservedBson()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");var before=first.ToJson();var second=Next(first,2,"replacement");
        Assert.IsTrue(MongoNativeHolonHistory.Stage(second,first));
        Assert.IsFalse(second.Contains(MongoNativeHolonHistory.Field),"history must not be embedded in the record");
        var entry=Pending(second);
        Assert.IsFalse(second.Contains(MongoHolonVersionStore.PendingField));
        Assert.AreEqual(first["_id"],entry["Key"]);Assert.AreEqual(1,entry["Version"].AsInt32);
        Assert.AreEqual(first["_id"].ToString()+":"+entry["sha256"].AsString,entry["_id"].AsString);
        var versions=MongoNativeHolonHistory.Read(second,versions:new[]{entry});
        CollectionAssert.AreEqual(new[]{1,2},versions.Select(row=>row.Version).ToArray());
        Assert.AreEqual("original",versions[0].Name);Assert.AreEqual(before,first.ToJson());
    }

    [TestMethod]
    public void SameObservedRevisionAlwaysMapsToTheSameVersionRecordId()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");
        var a=Next(first,2,"a");var b=Next(first,2,"b");MongoNativeHolonHistory.Stage(a,first);MongoNativeHolonHistory.Stage(b,first);
        Assert.AreEqual(Pending(a)["_id"],Pending(b)["_id"],"two writers that observed one revision share one idempotent version record");
    }

    [TestMethod]
    public void PendingRecordIsLoudIfAWriterForgetsToFlush()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");var second=Next(first,2,"replacement");
        MongoNativeHolonHistory.Stage(second,first);
        Assert.IsTrue(second.Contains(MongoHolonVersionStore.PendingField));
        Assert.IsTrue(MongoHolonVersionStore.PendingField.StartsWith('$'),"MongoDB rejects a top-level $ field, so an unflushed write fails instead of losing history");
    }

    [TestMethod]
    public void ModifiedVersionChecksumIsRejected()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");var second=Next(first,2,"replacement");MongoNativeHolonHistory.Stage(second,first);
        var entry=Pending(second);entry["sha256"]=new string('0',64);
        Assert.ThrowsException<System.IO.InvalidDataException>(()=>MongoNativeHolonHistory.Read(second,versions:new[]{entry}));
    }

    [TestMethod]
    public void VersionRecordOfAnotherRecordIsRejected()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");var second=Next(first,2,"replacement");MongoNativeHolonHistory.Stage(second,first);
        var entry=Pending(second);entry["Key"]=ObjectId.GenerateNewId().ToString();
        Assert.ThrowsException<System.IO.InvalidDataException>(()=>MongoNativeHolonHistory.Read(second,versions:new[]{entry}));
    }

    [TestMethod]
    public void VersionRecordKeepsNativeDateWithoutGuessingDateLookingString()
    {
        var id=Guid.NewGuid();var observed=Document(id,1,"original");
        observed["MetaData"]=new BsonDocument{{"date",new BsonDateTime(new DateTime(2026,10,24,0,0,0,DateTimeKind.Utc))},{"dateText","2026-10-24T00:00:00Z"}};
        var next=Next(observed,2,"replacement");MongoNativeHolonHistory.Stage(next,observed);
        var old=MongoNativeHolonHistory.Read(next,versions:new[]{Pending(next)}).Single(row=>row.Version==1);
        Assert.IsInstanceOfType(old.MetaData["date"],typeof(DateTime));
        Assert.IsInstanceOfType(old.MetaData["dateText"],typeof(string));
        Assert.AreEqual("2026-10-24T00:00:00Z",old.MetaData["dateText"]);
    }

    [TestMethod]
    public void NativeSnapshotTamperingIsRejected()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");var next=Next(first,2,"replacement");MongoNativeHolonHistory.Stage(next,first);
        var entry=Pending(next);entry["bson"]["Name"]="tampered";
        Assert.ThrowsException<System.IO.InvalidDataException>(()=>MongoNativeHolonHistory.Read(next,versions:new[]{entry}));
    }

    [TestMethod]
    public void LegacyEmbeddedArchiveIsCarriedForwardUnchangedAndNeverExtended()
    {
        var id=Guid.NewGuid();var original=Document(id,1,"legacy");
        var core=DataHelper.ConvertMongoEntityToOASISHolon(BsonSerializer.Deserialize<NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon>(original),true);
        var json=StoredRecordJson.Serialize<IHolon>(core);
        var entry=new BsonDocument{{"json",json},{"sha256",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)))}};
        var observed=Next(original,2,"observed");observed[MongoNativeHolonHistory.Field]=new BsonDocument{{"schema",1},{"records",new BsonArray{entry}}};
        var next=Next(observed,3,"next");MongoNativeHolonHistory.Stage(next,observed);
        Assert.AreEqual(1,next[MongoNativeHolonHistory.Field]["records"].AsBsonArray.Count,"the embedded archive must not grow");
        CollectionAssert.AreEqual(entry.ToBson(),next[MongoNativeHolonHistory.Field]["records"][0].AsBsonDocument.ToBson());
        CollectionAssert.AreEqual(new[]{1,2,3},MongoNativeHolonHistory.Read(next,versions:new[]{Pending(next)}).Select(row=>row.Version).ToArray());
    }

    [TestMethod]
    public void RecordBeingMigratedInBothFormsReadsOnce()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");var second=Next(first,2,"replacement");MongoNativeHolonHistory.Stage(second,first);
        var entry=Pending(second);
        second[MongoNativeHolonHistory.Field]=new BsonDocument{{"schema",2},{"records",new BsonArray{new BsonDocument{{"bson",entry["bson"]},{"sha256",entry["sha256"]}}}}};
        CollectionAssert.AreEqual(new[]{1,2},MongoNativeHolonHistory.Read(second,versions:new[]{entry}).Select(row=>row.Version).ToArray());
    }

    [TestMethod]
    public void CurrentOnlyOptOutWritesNoVersionRecordAndKeepsExistingArchive()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");var second=Next(first,2,"replacement");
        Assert.IsFalse(MongoNativeHolonHistory.Stage(second,first,retainHistory:false));
        Assert.IsFalse(second.Contains(MongoHolonVersionStore.PendingField));
        Assert.IsFalse(second.Contains(MongoNativeHolonHistory.Field));
        var third=Next(second,3,"third");third.Remove(MongoNativeHolonHistory.Field);
        var archived=Next(first,2,"archived-source");
        MongoNativeHolonHistory.Stage(archived,first);var kept=Pending(archived);
        archived[MongoNativeHolonHistory.Field]=new BsonDocument{{"schema",2},{"records",new BsonArray{new BsonDocument{{"bson",kept["bson"]},{"sha256",kept["sha256"]}}}}};
        var fourth=Next(archived,3,"fourth");
        Assert.IsFalse(MongoNativeHolonHistory.Stage(fourth,archived,retainHistory:false));
        CollectionAssert.AreEqual(archived[MongoNativeHolonHistory.Field].AsBsonDocument.ToBson(),fourth[MongoNativeHolonHistory.Field].AsBsonDocument.ToBson());
    }

    [TestMethod]
    public void HolonSavedThousandsOfTimesKeepsItsDocumentBounded()
    {
        var id=Guid.NewGuid();var current=Document(id,1,"v1");var versions=new List<BsonDocument>();
        var baseline=current.ToBson().Length;
        for(var version=2;version<=2000;version++)
        {
            var next=Next(current,version,"v"+version);
            MongoNativeHolonHistory.Stage(next,current);versions.Add(Pending(next));current=next;
        }
        Assert.IsTrue(current.ToBson().Length<baseline+256,$"document grew from {baseline} to {current.ToBson().Length} bytes");
        Assert.AreEqual(2000,MongoNativeHolonHistory.Read(current,versions:versions).Count);
    }

    [TestMethod]
    public void ValidChecksumDoesNotAllowArchivedVersionAfterCurrent()
    {
        var id=Guid.NewGuid();var archived=Document(id,3,"archived");var current=Next(archived,4,"current");
        MongoNativeHolonHistory.Stage(current,archived);var entry=Pending(current);
        current["Version"]=2;
        Assert.ThrowsException<System.IO.InvalidDataException>(()=>MongoNativeHolonHistory.Read(current,versions:new[]{entry}));
    }

    [TestMethod]
    public void BackwardsStagingFailsWithoutChangingReplacement()
    {
        var id=Guid.NewGuid();var observed=Document(id,3,"observed");var current=Next(observed,2,"backwards");var before=current.ToJson();
        Assert.ThrowsException<System.IO.InvalidDataException>(()=>MongoNativeHolonHistory.Stage(current,observed));
        Assert.AreEqual(before,current.ToJson());
    }

    [DataTestMethod]
    [DataRow(true)] [DataRow(false)]
    public void InvalidCurrentIdentityOrVersionIsRejected(bool emptyId)
    {
        var current=Document(emptyId?Guid.Empty:Guid.NewGuid(),emptyId?1:-1,"invalid");
        Assert.ThrowsException<System.IO.InvalidDataException>(()=>MongoNativeHolonHistory.Read(current));
    }

    [TestMethod]
    public void SameLogicalVersionCanBePreservedButCannotBeSilentlySelected()
    {
        var id=Guid.NewGuid();var first=Document(id,1,"original");var second=Next(first,1,"replacement");MongoNativeHolonHistory.Stage(second,first);var one=Pending(second);
        Assert.ThrowsException<System.IO.InvalidDataException>(()=>MongoNativeHolonHistory.Read(second,versions:new[]{one}));
        var third=Next(second,2,"next");MongoNativeHolonHistory.Stage(third,second);var two=Pending(third);
        Assert.AreEqual(3,MongoNativeHolonHistory.Read(third,false,versions:new[]{one,two}).Count);
    }
}

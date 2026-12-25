using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests;

[TestClass]
public class MongoRevisionArchiveProjectionTests
{
    private const string Archive = "OasisHolonRevisionArchive";

    [TestMethod]
    public void TheArchiveIsExcludedAfterLeadingMatches_AndTheSourcePipelineIsNotChanged()
    {
        var source = new[] { new BsonDocument("$match", new BsonDocument("a", 1)), new BsonDocument("$limit", 2) };
        var result = MongoRevisionArchiveProjection.Without(source);
        Assert.AreEqual(3, result.Length);
        Assert.AreEqual("$project", result[1].GetElement(0).Name);
        Assert.AreEqual(0, result[1]["$project"][Archive].ToInt32());
        Assert.AreEqual(2, source.Length);
    }

    [TestMethod]
    public void JoinedAndUnionedRecordsAreExcludedToo()
    {
        var lookup = new BsonDocument("$lookup", new BsonDocument { { "from", "Holon" }, { "localField", "a" }, { "foreignField", "b" }, { "as", "c" } });
        var union = new BsonDocument("$unionWith", "Holon");
        var result = MongoRevisionArchiveProjection.Without(new[] { lookup, union });
        Assert.AreEqual(0, result[1]["$lookup"]["pipeline"][0]["$project"][Archive].ToInt32());
        Assert.AreEqual(0, result[2]["$unionWith"]["pipeline"][0]["$project"][Archive].ToInt32());
        Assert.IsFalse(lookup["$lookup"].AsBsonDocument.Contains("pipeline"));
    }

    [TestMethod]
    public void RetentionIsOffByDefault_AndSealedRecordsKeepEverything()
    {
        var database = "retention-" + Guid.NewGuid().ToString("N");
        var entry = MongoHolonVersionStore.NewEntry(new BsonDocument("_id", "k"), "k", 10);
        Assert.IsNull(MongoHolonVersionStore.Expired(database, entry));
        MongoHolonVersionStore.SetRetention(database, 0);
        Assert.IsNull(MongoHolonVersionStore.Expired(database, entry));
        MongoHolonVersionStore.SetRetention(database, 3);
        Assert.AreEqual(7, MongoHolonVersionStore.Expired(database, entry)["Version"]["$lte"].AsInt32);
        var sealedEntry = MongoHolonVersionStore.NewEntry(new BsonDocument { { "_id", "k" }, { "VersionSeal", "s" } }, "k", 10);
        Assert.IsNull(MongoHolonVersionStore.Expired(database, sealedEntry));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MongoHolonVersionStore.SetRetention(database, -1));
    }
}

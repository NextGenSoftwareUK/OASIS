using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests;

/// <summary>A point lookup by identity must be answerable from the HolonId index: the translated expression wraps every operand
/// and can never use one, so the identity condition is also emitted as a plain equality (or $in) next to it.</summary>
[TestClass]
public sealed class MongoCqlIdentitySeekTests
{
    private static readonly Guid Actor = Guid.NewGuid();

    private static BsonDocument RootMatch(Func<CosmicQuery<Holon>, CosmicQuery<Holon>> shape, bool inherited = false)
    {
        var access = CosmicQueryReadAccess.OwnerPublicOrShared(Actor, new[] { Guid.NewGuid() }, inherited);
        Assert.IsFalse(access.IsError, access.Message);
        var query = shape(CosmicQuery<Holon>.Create().WithReadAccess(access.Result).Result);
        var pipeline = new MongoCqlTranslator().CompileExecution(query, 1000).Pipeline;
        return pipeline.First(stage => stage.Contains("$match"))["$match"].AsBsonDocument;
    }

    [TestMethod]
    public void AnIdentityEqualityIsAlsoAPlainIndexableEquality()
    {
        var id = Guid.NewGuid();
        var match = RootMatch(query => query.Where(holon => holon.Id == id).Result);
        Assert.AreEqual(id.ToString("D"), match["HolonId"].AsString);
        Assert.IsTrue(match.Contains("$expr"), "The expression still decides the match.");
    }

    [TestMethod]
    public void AnIdentityMembershipIsAlsoAPlainIndexableIn()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var match = RootMatch(query => query.Where(holon => ids.Contains(holon.Id)).Result);
        CollectionAssert.AreEquivalent(ids.Select(id => id.ToString("D")).ToList(),
            match["HolonId"]["$in"].AsBsonArray.Select(value => value.AsString).ToList());
        Assert.IsTrue(match.Contains("$expr"));
    }

    [TestMethod]
    public void TheIdentitySeekAlsoNarrowsTheRootsBeforeAnInheritedWalk()
    {
        var id = Guid.NewGuid();
        var access = CosmicQueryReadAccess.OwnerPublicOrShared(Actor, new[] { Guid.NewGuid() }, true).Result;
        var query = CosmicQuery<Holon>.Create().WithReadAccess(access).Result.Where(holon => holon.Id == id).Result;
        var first = new MongoCqlTranslator().CompileExecution(query, 1000).Pipeline[0]["$match"].AsBsonDocument;
        Assert.AreEqual(id.ToString("D"), first["HolonId"].AsString);
    }

    [TestMethod]
    public void NoSeekIsAddedWhenTheExpressionCouldMatchWithoutAStoredIdentity()
    {
        // The expression reads a missing identity as the empty Guid, which a plain equality would not match.
        Assert.IsFalse(RootMatch(query => query.Where(holon => holon.Id == Guid.Empty).Result).Contains("HolonId"));
        // Only a conjunctive top-level identity condition pins the row.
        var id = Guid.NewGuid();
        Assert.IsFalse(RootMatch(query => query.Where(holon => holon.Id == id || holon.Name == "a").Result).Contains("HolonId"));
        Assert.IsFalse(RootMatch(query => query.Where(holon => holon.Id != id).Result).Contains("HolonId"));
        Assert.IsFalse(RootMatch(query => query.Where(holon => holon.Name == "a").Result).Contains("HolonId"));
    }

    [TestMethod]
    public void ConjunctiveFieldConditionsAreAlsoPlainConditions()
    {
        var parent = Guid.NewGuid();
        var match = RootMatch(query => query.Where(holon => holon.ParentHolonId == parent && holon.Name == "a"
            && holon.HolonType == Core.Enums.HolonType.Quest).Result);
        Assert.AreEqual(parent.ToString("D"), match["ParentHolonId"].AsString);
        Assert.AreEqual("a", match["Name"]["$eq"].AsString);
        Assert.AreEqual("string", match["Name"]["$type"].AsString);
        Assert.AreEqual((long)Core.Enums.HolonType.Quest, match["HolonType"].AsInt64);
        Assert.IsTrue(match.Contains("$expr"), "The expression still decides the match.");
    }

    [TestMethod]
    public void NoSeekIsAddedForAValueAnAbsentFieldReadsAs()
    {
        var match = RootMatch(query => query.Where(holon => holon.ParentHolonId == Guid.Empty && holon.Version == 0).Result);
        Assert.IsFalse(match.Contains("ParentHolonId"));
        Assert.IsFalse(match.Contains("Version"));
    }

    [TestMethod]
    public void TheNamespaceAdmissionFilterMatchesNothingFromTheIdIndex()
    {
        // { $expr: false } is evaluated per document and scanned the whole collection on every write.
        var filter = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories.HolonRepository.NoDocuments;
        Assert.AreEqual(1, filter.ElementCount);
        Assert.AreEqual("_id", filter.GetElement(0).Name);
        Assert.AreEqual(0, filter["_id"]["$in"].AsBsonArray.Count);
    }
}

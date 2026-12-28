using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests;

/// <summary>One unit of work reads the concrete-type catalogue once and every later command is answered from it. Its write
/// proves the version again inside its own transaction: a type enrolled in between is refused as a concurrent write.</summary>
[TestClass]
public sealed class MongoConcreteEnrolmentSnapshotTests
{
    private static ConcreteEnrolmentView View(params (string Root, string Fingerprint)[] entries) => new(entries);

    [TestMethod]
    public void NothingEnrolledHasTheEmptyVersion()
    {
        var none = View();
        Assert.IsFalse(none.HasEnrolled);
        Assert.AreEqual(string.Empty, none.Version);
        Assert.AreEqual(0, none.Count);
    }

    [TestMethod]
    public void TheVersionDependsOnTheEnrolledContentAndNotOnReadOrder()
    {
        var one = View(("Order", "fp-1"), ("Invoice", "fp-2"));
        var reordered = View(("Invoice", "fp-2"), ("Order", "fp-1"));
        Assert.IsTrue(one.HasEnrolled);
        Assert.AreEqual(one.Version, reordered.Version);
        Assert.AreNotEqual(one.Version, View(("Order", "fp-1")).Version);                       // an enrolment changes it
        Assert.AreNotEqual(one.Version, View(("Order", "fp-1"), ("Invoice", "fp-3")).Version); // a remapped manifest changes it
        Assert.AreNotEqual(string.Empty, one.Version);
        // Field boundaries are part of the digest: shifting a character between root and fingerprint is another catalogue.
        Assert.AreNotEqual(View(("ab", "c")).Version, View(("a", "bc")).Version);
    }

    [TestMethod]
    public void AUnitWithNoEarlierFactRecordsItsFirstAndAcceptsTheSameVersionAgain()
    {
        var unit = new CosmicUnitOfWorkSnapshot();
        var owner = new object();
        ConcreteEnrolmentView.Require(unit, owner, View());
        Assert.IsTrue(unit.TryGet<ConcreteEnrolmentView>(owner, ConcreteEnrolmentView.Slot, out var recorded));
        Assert.AreEqual(string.Empty, recorded!.Version);
        ConcreteEnrolmentView.Require(unit, owner, View());                                    // a second write of the unit: still the same catalogue
    }

    [TestMethod]
    public void AConcurrentEnrolmentBetweenTheReadsAndTheWriteIsRefused()
    {
        var unit = new CosmicUnitOfWorkSnapshot();
        var owner = new object();
        unit.Set(owner, ConcreteEnrolmentView.Slot, View());                                   // the unit's reads saw nothing enrolled
        var enrolled = View(("Order", "fp-1"));                                                // the write's transaction sees a new type
        var refused = Assert.ThrowsException<MongoConcreteEnrolmentChangedException>(() => ConcreteEnrolmentView.Require(unit, owner, enrolled));
        Assert.AreEqual(string.Empty, refused.Seen);
        Assert.AreEqual(enrolled.Version, refused.Actual);
        // It is reported as a concurrent write, which the caller retries as a whole new unit (new reads, new snapshot).
        Assert.IsTrue(MongoTransactionFailure.IsWriteConflict(refused));
        // The refusal does not rewrite what the unit saw: the unit stays refused until it ends.
        Assert.ThrowsException<MongoConcreteEnrolmentChangedException>(() => ConcreteEnrolmentView.Require(unit, owner, enrolled));
        unit.Reset();                                                                          // the retry's unit
        ConcreteEnrolmentView.Require(unit, owner, enrolled);
    }

    [TestMethod]
    public void ARemappedManifestBetweenReadsAndWriteIsRefusedToo()
    {
        var unit = new CosmicUnitOfWorkSnapshot();
        var owner = new object();
        unit.Set(owner, ConcreteEnrolmentView.Slot, View(("Order", "fp-1")));
        Assert.ThrowsException<MongoConcreteEnrolmentChangedException>(() => ConcreteEnrolmentView.Require(unit, owner, View(("Order", "fp-2"))));
        ConcreteEnrolmentView.Require(unit, owner, View(("Order", "fp-1")));
    }

    [TestMethod]
    public void OutsideAUnitOfWorkNothingIsRememberedOrRefused()
    {
        ConcreteEnrolmentView.Require(null, new object(), View(("Order", "fp-1")));
    }

    [TestMethod]
    public void AnotherStoresFactIsNeverComparedWithThisOne()
    {
        var unit = new CosmicUnitOfWorkSnapshot();
        var storeA = new object();
        var storeB = new object();
        unit.Set(storeA, ConcreteEnrolmentView.Slot, View());
        ConcreteEnrolmentView.Require(unit, storeB, View(("Order", "fp-1")));
        Assert.IsTrue(unit.TryGet<ConcreteEnrolmentView>(storeA, ConcreteEnrolmentView.Slot, out var a));
        Assert.IsFalse(a!.HasEnrolled);
    }
}

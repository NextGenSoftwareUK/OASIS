using System.Diagnostics;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class CosmicUnitOfWorkSnapshotTests
{
    private sealed class Remembered(string value) { public readonly string Value=value; }

    [Fact]
    public void ARecordedFactIsReturnedToTheSameOwnerAndSlotOnly()
    {
        var unit=new CosmicUnitOfWorkSnapshot();var ownerA=new object();var ownerB=new object();
        Assert.False(unit.TryGet<Remembered>(ownerA,"enrolment",out _));
        unit.Set(ownerA,"enrolment",new Remembered("v1"));
        Assert.True(unit.TryGet<Remembered>(ownerA,"enrolment",out var found));Assert.Equal("v1",found.Value);
        Assert.False(unit.TryGet<Remembered>(ownerB,"enrolment",out _));          // another store never reads this store's fact
        Assert.False(unit.TryGet<Remembered>(ownerA,"other-slot",out _));
        Assert.False(unit.TryGet<string>(ownerA,"enrolment",out _));        // another fact type is a different fact
    }

    [Fact]
    public void ResetEndsTheUnitSoTheNextCommandAsksTheStoreAgain()
    {
        var unit=new CosmicUnitOfWorkSnapshot();var owner=new object();
        unit.Set(owner,"enrolment",new Remembered("v1"));
        unit.Reset();
        Assert.False(unit.TryGet<Remembered>(owner,"enrolment",out _));
        unit.Set(owner,"enrolment",new Remembered("v2"));
        Assert.True(unit.TryGet<Remembered>(owner,"enrolment",out var again));Assert.Equal("v2",again.Value);
    }

    [Fact]
    public void AFactIsNeverReliedOnPastTheMaximumAge()
    {
        long now=1000;var unit=new CosmicUnitOfWorkSnapshot(()=>now);var owner=new object();
        var limit=(long)(CosmicUnitOfWorkSnapshot.MaximumAge.TotalSeconds*Stopwatch.Frequency);
        unit.Set(owner,"enrolment",new Remembered("v1"));
        now+=limit;                                                          // exactly at the bound: still the same unit
        Assert.True(unit.TryGet<Remembered>(owner,"enrolment",out _));
        now+=1;                                                              // past it: forgotten, never served
        Assert.False(unit.TryGet<Remembered>(owner,"enrolment",out _));
        unit.Set(owner,"enrolment",new Remembered("v2"));                          // the age clock restarts with the next fact
        now+=limit;
        Assert.True(unit.TryGet<Remembered>(owner,"enrolment",out var fresh));Assert.Equal("v2",fresh.Value);
    }

    [Fact]
    public void EnterMakesTheSnapshotCurrentForTheFlowAndRestoresThePreviousOne()
    {
        Assert.Null(CosmicUnitOfWorkSnapshot.Current);
        var outer=new CosmicUnitOfWorkSnapshot();var inner=new CosmicUnitOfWorkSnapshot();
        using(CosmicUnitOfWorkSnapshot.Enter(outer))
        {
            Assert.Same(outer,CosmicUnitOfWorkSnapshot.Current);
            var scope=CosmicUnitOfWorkSnapshot.Enter(inner);
            Assert.Same(inner,CosmicUnitOfWorkSnapshot.Current);
            scope.Dispose();scope.Dispose();                                 // disposing twice never restores twice
            Assert.Same(outer,CosmicUnitOfWorkSnapshot.Current);
        }
        Assert.Null(CosmicUnitOfWorkSnapshot.Current);
    }

    [Fact]
    public async Task TheSnapshotFlowsThroughAwaitsButNotIntoOtherFlows()
    {
        var unit=new CosmicUnitOfWorkSnapshot();
        using(CosmicUnitOfWorkSnapshot.Enter(unit))
        {
            await Task.Delay(1);
            Assert.Same(unit,CosmicUnitOfWorkSnapshot.Current);
            Assert.Same(unit,await Task.Run(()=>CosmicUnitOfWorkSnapshot.Current));
        }
        Assert.Null(await Task.Run(()=>CosmicUnitOfWorkSnapshot.Current));
    }

    [Fact]
    public void InvalidArgumentsAreRefused()
    {
        var unit=new CosmicUnitOfWorkSnapshot();
        Assert.Throws<ArgumentNullException>(()=>CosmicUnitOfWorkSnapshot.Enter(null!));
        Assert.Throws<ArgumentNullException>(()=>unit.Set<Remembered>(null!,"slot",new Remembered("x")));
        Assert.Throws<ArgumentException>(()=>unit.Set(new object(),"",new Remembered("x")));
        Assert.Throws<ArgumentNullException>(()=>unit.Set<Remembered>(new object(),"slot",null!));
        Assert.Throws<ArgumentNullException>(()=>unit.TryGet<Remembered>(null!,"slot",out _));
        Assert.Throws<ArgumentException>(()=>unit.TryGet<Remembered>(new object(),null!,out _));
    }

    [Fact]
    public async Task ASessionsSaveChangesEndsItsUnitOfWorkEvenWhenTheWriteIsRefused()
    {
        var dna=new OASISDNA {OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS {HyperDriveMode=HyperDriveModes.V2}};
        var provider=new Mock<ICosmicQueryStorageProvider>(MockBehavior.Strict);
        provider.SetupGet(p=>p.QueryProviderType).Returns(ProviderType.MongoDBOASIS);
        using var session=CosmicSession.Create(new HolonManager(null,dna,new ProviderManager(null,dna)),
            provider.Object,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result).Result;
        var owner=new object();
        session.UnitOfWorkSnapshot.Set(owner,"enrolment",new Remembered("v1"));
        Assert.True(session.UnitOfWorkSnapshot.TryGet<Remembered>(owner,"enrolment",out _));
        var refused=await session.SaveChangesAsync(null!);
        Assert.Equal("COSMIC_SESSION_WRITE_INTENT_REQUIRED",refused.ErrorCode);
        Assert.False(session.UnitOfWorkSnapshot.TryGet<Remembered>(owner,"enrolment",out _));
        Assert.Null(CosmicUnitOfWorkSnapshot.Current);                       // the write's scope never leaks to the caller
    }
}

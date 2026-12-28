using System;
using System.Linq;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed class AdventurePrizeTests
{
    [Fact]
    public void EveryTrackDeliversOnceIncludingAfterHatching()
    {
        var eggs=new List<Egg>();
        var actor=Guid.NewGuid();
        var keys=new[]{"Weekly-20270103","Monthly-20270101","Quarterly-20270101","Annual-20270101","Ongoing-1"};
        var now=DateTime.UtcNow;
        Assert.Equal(keys,EggsManager.ApplyAdventurePrizes(actor,keys,eggs,now));
        Assert.Equal(5,eggs.Count);
        Assert.Equal(3,eggs.Count(e=>e.IsHatched));
        Assert.Equal("Celestial Dragon",eggs[3].HatchedPets.Single().Name);
        Assert.All(eggs.Where(e=>e.IsHatched),e=>Assert.Equal(1,e.HatchedPets.Single().Level));
        eggs[0].IsHatched=true;
        Assert.Equal(keys,EggsManager.ApplyAdventurePrizes(actor,keys,eggs,now.AddDays(2)));
        Assert.Equal(5,eggs.Count);
    }

    [Fact]
    public void FullNestWaitsUntilSpaceOpens()
    {
        var eggs=new List<Egg>();
        var actor=Guid.NewGuid();
        var keys=new[]{"Weekly-20270103","Weekly-20270110","Weekly-20270117","Weekly-20270124"};
        Assert.Equal(3,EggsManager.ApplyAdventurePrizes(actor,keys,eggs,DateTime.UtcNow).Length);
        eggs[0].IsHatched=true;
        Assert.Equal(keys,EggsManager.ApplyAdventurePrizes(actor,keys,eggs,DateTime.UtcNow));
        Assert.Equal(4,eggs.Count);
    }
}

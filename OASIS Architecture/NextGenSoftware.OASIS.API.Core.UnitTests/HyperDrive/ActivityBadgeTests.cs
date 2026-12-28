using System;
using System.Linq;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed class ActivityBadgeTests
{
    [Fact]
    public void ClockNeedsFreshFixesAtOneVenue()
    {
        var id=Guid.NewGuid();
        var start=DateTime.UtcNow;
        var clock=KarmaManager.AdvanceActivity(null,id,start,start);
        for(int i=20;i<=3600;i+=20)
            clock=KarmaManager.AdvanceActivity(clock,id,start.AddSeconds(i),start.AddSeconds(i));
        Assert.Equal(3600d,clock.Seconds);
        Assert.Same(clock,KarmaManager.AdvanceActivity(clock,id,start.AddSeconds(3601),clock.Fix));
        Assert.Equal(0d,KarmaManager.AdvanceActivity(clock,id,start.AddSeconds(3650),start.AddSeconds(3650)).Seconds);
        Assert.Equal(0d,KarmaManager.AdvanceActivity(clock,Guid.NewGuid(),start.AddSeconds(3620),start.AddSeconds(3620)).Seconds);
    }

    [Fact]
    public void PartnerAndGpsAreBothRequiredAndPaidOnce()
    {
        var now=DateTime.UtcNow;
        var v=new PlaceVisitRecord{Category="Yoga",VenueConfirmedUtc=now};
        var visits=new List<PlaceVisitRecord>{v};
        Assert.False(KarmaManager.ActivityEligible(v,visits,true));
        v.ActivityQualifiedUtc=now;
        v.VenueConfirmedUtc=null;
        Assert.False(KarmaManager.ActivityEligible(v,visits,true));
        Assert.True(KarmaManager.ActivityEligible(v,visits,false));
        v.VenueConfirmedUtc=now;
        Assert.True(KarmaManager.ActivityEligible(v,visits,true));
        v.Karma=100; v.ActivityCompletedUtc=now;
        Assert.False(KarmaManager.ActivityEligible(v,visits,true));
        var other=new PlaceVisitRecord{Category="Yoga",ActivityQualifiedUtc=now,VenueConfirmedUtc=now};
        Assert.False(KarmaManager.ActivityEligible(other,visits,true));
        other.ActivityQualifiedUtc=now.AddDays(1);
        Assert.True(KarmaManager.ActivityEligible(other,visits,true));
    }

    [Fact]
    public void OneAvatarKeepsFirstSourceAcrossApps()
    {
        var now=DateTime.UtcNow;
        var badge=Assert.Single(KarmaManager.ActivityBadges(new[]{
            new PlaceVisitRecord{Category="Tennis",ActivityCompletedUtc=now,OApp="One World"},
            new PlaceVisitRecord{Category="Tennis",ActivityCompletedUtc=now.AddDays(-1),OApp="Our World"},
            new PlaceVisitRecord{Category="Yoga",Karma=100}}));
        Assert.Equal("Our World",badge.Source);
        Assert.Equal("activity.tennis",badge.Code);
        Assert.Equal(60,KarmaManager.ActivityMinutes("Tennis"));
        Assert.Equal(15,KarmaManager.ActivityMinutes("Cafe"));
        Assert.Equal(0,KarmaManager.ActivityMinutes("Park"));
    }
}

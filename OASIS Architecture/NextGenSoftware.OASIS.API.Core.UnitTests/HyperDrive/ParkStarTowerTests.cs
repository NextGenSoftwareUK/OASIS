using System;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

public class ParkStarTowerTests
{
    readonly Guid a=Guid.NewGuid(), b=Guid.NewGuid();
    static PlaceVisitRecord Park(DateTime now)=>new(){Id=Guid.NewGuid(),PlaceId="oak",Category="Park",VisitedUtc=now};
    [Fact]
    public void EveryUpgradeRequiresTimeFriendsAndTheRightCrystals()
    {
        var tower=new ParkStarTower{PlaceId="oak"};
        var now=new DateTime(2027,1,1,12,0,0,DateTimeKind.Utc);
        Assert.False(tower.CanBuild(0));
        for(int level=1;level<=10;level++)
        {
            var tier=ParkStarTower.Rules(level);
            var start=now;
            var first=Guid.NewGuid();
            for(int day=0;day<tier.Days;day++)
            {
                Assert.True(tower.Channel(a,day==0?first:Guid.NewGuid(),Park(now),now));
                Assert.False(tower.Channel(a,Guid.NewGuid(),Park(now),now));
                Assert.True(tower.Channel(b,Guid.NewGuid(),Park(now),now));
                now=now.AddDays(1);
            }
            Assert.False(tower.Ready(now.AddSeconds(-1)));
            Assert.True(tower.Ready(now));
            Assert.False(tower.Channel(a,first,Park(now),now));
            Assert.Equal(start,tower.BeganUtc);
            tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
            Assert.Equal(level-1,tower.Level);
            for(int i=0;i<tier.LocalCrystals;i++)
            {
                var receipt=Guid.NewGuid();
                Assert.True(tower.Socket(a,receipt,false,Park(now),now));
                Assert.False(tower.Socket(a,receipt,false,Park(now),now));
            }
            if(level>=8) Assert.Equal(level-1,tower.Level);
            for(int i=0;i<tier.AtlanteanCrystals;i++)
                Assert.True(tower.Socket(b,Guid.NewGuid(),true,Park(now),now));
            Assert.Equal(level,tower.Level);
            Assert.True(tower.CanBuild(tier.RadiusMetres));
            Assert.False(tower.CanBuild(tier.RadiusMetres+.01));
            Assert.False(tower.CanBuild(double.NaN));
            Assert.False(tower.Ready(now));
        }
        Assert.Throws<InvalidOperationException>(()=>tower.Channel(a,Guid.NewGuid(),Park(now),now));
    }

    [Fact]
    public void ParkReadAndChannelBindToVisitAndNeverReturnAPlayerList()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var project=new ParkStarTower{PlaceId="oak"};
        var cmd=new CrossTimeCommand{Action="ParkTower",OperationId=Guid.NewGuid(),VisitId=visit.Id};
        CrossTimeView Turn(Guid actor,bool rescued=true)=>CrossTimeManager.ParkTurn(project,actor,cmd,visit,rescued,now);
        Assert.Empty(Turn(a,false).Actions);
        var read=Turn(a);
        Assert.Equal(0,read.Revision);
        Assert.Null(project.BeganUtc);
        Assert.Equal("ChannelLight",Assert.Single(read.Actions));
        cmd.Action="ChannelLight";
        cmd.SessionId=CrossTimeManager.ParkProjectId("elm");
        Assert.Throws<InvalidOperationException>(()=>Turn(a));
        cmd.SessionId=read.SessionId;
        Assert.Throws<InvalidOperationException>(()=>Turn(a,false));
        var first=Turn(a);
        Assert.True(first.ParkTower.HelpedToday);
        Assert.Empty(first.Actions);
        Assert.Equal(1,Turn(a).Revision);
        Assert.Throws<InvalidOperationException>(()=>Turn(b));
        cmd.Revision=1;
        var second=Turn(b);
        Assert.Equal(2,second.ParkTower.Light);
        Assert.Equal(2,second.ParkTower.Helpers);
        Assert.Equal(2,second.Revision);
        Assert.Equal(now.AddDays(2),second.ParkTower.ReadyAfterUtc);
        var json=JsonConvert.SerializeObject(second);
        Assert.DoesNotContain(a.ToString(),json);
        Assert.DoesNotContain(b.ToString(),json);
        Assert.DoesNotContain("oak",json);
        Assert.DoesNotContain(visit.Id.ToString(),json);
        now=now.AddSeconds(91);
        Assert.Throws<InvalidOperationException>(()=>Turn(a));
    }

    [Fact]
    public void SoloCannotActivateAndWrongOrOldFixesCannotContribute()
    {
        var tower=new ParkStarTower{PlaceId="oak"};
        var now=DateTime.UtcNow;
        var other=Park(now);
        other.PlaceId="elm";
        Assert.Throws<InvalidOperationException>(()=>tower.Channel(a,Guid.NewGuid(),other,now));
        Assert.Throws<InvalidOperationException>(()=>tower.Channel(a,Guid.NewGuid(),Park(now.AddSeconds(-91)),now));
        Assert.Null(tower.BeganUtc);
        for(int day=0;day<4;day++,now=now.AddDays(1))
            Assert.True(tower.Channel(a,Guid.NewGuid(),Park(now),now));
        Assert.False(tower.Ready(now));
        Assert.False(tower.Socket(a,Guid.NewGuid(),false,Park(now),now));
        Assert.True(tower.Channel(b,Guid.NewGuid(),Park(now),now));
        Assert.True(tower.Ready(now));
        Assert.False(tower.Socket(a,Guid.NewGuid(),true,Park(now),now));
    }
}

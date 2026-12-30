using System;
using System.Linq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

public class StarTowerTests
{
    [Theory]
    [InlineData(true,0)]
    [InlineData(false,1)]
    public void PartnersRebuildAcrossReloadsWithoutSpendingTwice(bool rain,int orientation)
    {
        var id=new Guid(orientation,0,0,new byte[8]);
        if(orientation==0) id=new Guid(2,0,0,new byte[8]);
        var now=DateTime.UtcNow;
        var gate=new CrossTimeManager.Gate {Stage="Bloom",Keeper=Guid.NewGuid(),Guide=Guid.NewGuid(),Revision=12,Sanctuary=true};
        var steps=new[]{"TowerGather","TowerRepair","TowerMirror0","TowerMirror1","TowerMirror2","TowerMirror3",
            rain?"TowerWater":"TowerFire","TowerAir","TowerEarth"};
        for(int i=0;i<steps.Length;i++)
        {
            Guid actor=i%2==0?gate.Guide:gate.Keeper, other=i%2==0?gate.Keeper:gate.Guide;
            var cmd=new CrossTimeCommand {SessionId=id,Action=steps[i],OperationId=Guid.NewGuid(),Revision=gate.Revision};
            Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,other,cmd,null,now));
            var view=CrossTimeManager.Apply(gate,actor,cmd,null,now);
            Assert.Equal("Bloom",view.Stage);
            Assert.True(view.HasBlueprint);
            Assert.Empty(view.StarTower.Actions);
            Assert.Equal(i+1,view.StarTower.Phase);
            Assert.Equal(i+13,view.Revision);
            gate=JsonConvert.DeserializeObject<CrossTimeManager.Gate>(JsonConvert.SerializeObject(gate));
            Assert.Equal(view.Revision,CrossTimeManager.Apply(gate,actor,cmd,null,now).Revision);
            var read=CrossTimeManager.Apply(gate,other,new(){SessionId=id,Action="Read"},null,now);
            if(i<8) Assert.Contains(steps[i+1],read.StarTower.Actions);
            else Assert.Empty(read.StarTower.Actions);
            cmd.Action="TowerGather";
            Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,other,cmd,null,now));
            cmd.OperationId=Guid.NewGuid();
            Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,actor,cmd,null,now));
        }
        var end=CrossTimeManager.Apply(gate,gate.Keeper,new(){SessionId=id,Action="Read"},null,now);
        Assert.Equal(9,gate.Receipts.Count);
        Assert.Equal(rain,end.StarTower.Rain);
        Assert.Equal(orientation==0?12:3,end.StarTower.Mirrors);
        Assert.Contains("FindKey",end.Actions);
        Assert.False(end.KeyCollected);
        Assert.DoesNotContain(gate.Guide.ToString(),JsonConvert.SerializeObject(end));
    }

    [Fact]
    public void OutdoorRepairsRequireOriginalParkAndBothSeats()
    {
        var now=DateTime.UtcNow;
        var gate=new CrossTimeManager.Gate {Stage="Bloom",Keeper=Guid.NewGuid(),Revision=14,Landmark="home",TowerPhase=1};
        var visit=new PlaceVisitRecord{Id=Guid.NewGuid(),PlaceId="home",Category="Park",VisitedUtc=now};
        var cmd=new CrossTimeCommand{Action="TowerRepair",Revision=14,SessionId=Guid.NewGuid(),OperationId=Guid.NewGuid(),VisitId=visit.Id};
        CrossTimeView Repair()=>CrossTimeManager.Apply(gate,gate.Keeper,cmd,visit,now);
        Assert.Throws<InvalidOperationException>(()=>Repair());
        gate.Guide=Guid.NewGuid();
        gate.Stage="Buried";
        Assert.Throws<InvalidOperationException>(()=>Repair());
        gate.Stage="Bloom";
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,Guid.NewGuid(),cmd,visit,now));
        visit.PlaceId="elsewhere";
        Assert.Throws<InvalidOperationException>(()=>Repair());
        visit.PlaceId="home";
        visit.VisitedUtc=now.AddMinutes(-2);
        Assert.Throws<InvalidOperationException>(()=>Repair());
        Assert.Empty(gate.Receipts);
        visit.VisitedUtc=now;
        Assert.Equal(2,Repair().StarTower.Phase);
        Assert.Equal(15,CrossTimeManager.Apply(gate,gate.Keeper,cmd,null,now.AddDays(1)).Revision);
    }
}

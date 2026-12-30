using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

public class TowerListTests
{
    [Fact]
    public async Task BothPartnersKeepTowersAfterNewerRescuesAndKeyCollection()
    {
        var player=Guid.NewGuid();
        var partner=Guid.NewGuid();
        var ids=Enumerable.Range(0,7).Select(_=>Guid.NewGuid()).ToArray();
        var history=new Dictionary<string,object> {
            ["keeper"]=ids[0],["previousKeepers"]=string.Join(",",ids.Skip(1).Take(3)),
            ["guide"]=ids[1],["previousGuides"]=string.Join(",",ids.Skip(4))
        };
        var reads=new HashSet<Guid>();
        var view=await CrossTimeManager.TowerListAsync(history,player,id=>{
            Assert.True(reads.Add(id));
            int i=Array.IndexOf(ids,id);
            var gate=new CrossTimeManager.Gate {
                Keeper=i<4?player:partner,Guide=i<4?partner:player,
                Stage=i==0?"Leaves":"Bloom",KeyCollected=true,TowerPhase=i switch {1=>9,2=>3,4=>8,5=>9,_=>0},
                TowerRain=i==5, Sanctuary=i==4
            };
            if(i==3) gate.Guide=Guid.Empty;
            if(i==6) gate.Guide=Guid.NewGuid();
            return Task.FromResult(gate);
        });
        Assert.Equal(7,reads.Count);
        Assert.Equal("Towers",view.Stage);
        Assert.Empty(view.Actions);
        Assert.Equal(new[]{"Aim","Cast","Sparks","Rain"},view.RecentRescues.Select(x=>x.Stage));
        Assert.Equal(new[]{ids[2],ids[4],ids[1],ids[5]},view.RecentRescues.Select(x=>x.SessionId));
        Assert.True(view.RecentRescues[1].Sanctuary);
        Assert.All(view.RecentRescues,row=>Assert.Null(row.RemainingSeconds));
    }

    [Fact]
    public async Task EmptyTowerListNeedsNoGateOrLocation()
    {
        var view=await CrossTimeManager.TowerListAsync(new Dictionary<string,object>(),Guid.NewGuid(),
            _=>throw new InvalidOperationException());
        Assert.Empty(view.RecentRescues);
        Assert.Null(view.Signal);
    }
}

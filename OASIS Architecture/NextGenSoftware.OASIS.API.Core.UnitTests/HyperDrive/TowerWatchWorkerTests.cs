using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OGEngine.Shared;
using Xunit;

public class TowerWatchWorkerTests
{
    [Fact]
    public async Task OnlyCommittedDropsPayAndRetryWithoutAnotherVisit()
    {
        var site=CrossTimeManager.ParkProjectId("wood");
        var utc=new DateTime(2026,2,3,0,0,0,DateTimeKind.Utc);
        while(WorldJourney.RaidRoll(site,WorldJourney.RaidWindow(site,utc),5)%100<90)
            utc=utc.AddHours(12);
        var first=Guid.NewGuid();
        var second=Guid.NewGuid();
        var tower=new ParkStarTower {PlaceId="wood",Level=2,ParkLatitude=10,ParkLongitude=11,
            RaidWindow=WorldJourney.RaidWindow(site,utc)-1,RaidWardens=new(){first,second}};
        var row=new STARNETHolon(HolonType.Portal){Id=site,CreatedByAvatarId=Guid.NewGuid(),
            IsPublic=false,MetaData=new Dictionary<string,object>()};
        row.MetaData[ParkStarTower.Key]=JsonConvert.SerializeObject(tower);
        var credits=new Dictionary<Guid,Guid>();
        bool reject=true,offline=true;
        int advances=0;
        Task<bool> Pass()=>TowerWatchWorker.ProcessConfirmed(TowerWatchWorker.Due(row,utc),site,utc,
            (player,key,amount)=>{
                if(player==second && offline) return Task.FromResult(false);
                if(credits.TryGetValue(player,out var old)) Assert.Equal(old,key);
                credits[player]=key;
                return Task.FromResult(true);
            },guards=>{ advances++; return Task.FromResult(0); },json=>{
                if(!reject) row.MetaData[ParkStarTower.Key]=json;
                return Task.FromResult(!reject);
            });
        Assert.False(await Pass());
        Assert.Empty(credits);
        reject=false;
        Assert.True(await Pass());
        Assert.Empty(credits);
        Assert.Equal(2,TowerWatchWorker.Due(row,utc).WaveDrops.Count);
        reject=true;
        Assert.False(await Pass());
        Assert.Single(credits);
        reject=false;
        Assert.True(await Pass());
        Assert.Single(TowerWatchWorker.Due(row,utc).WaveDrops);
        Assert.False(await Pass());
        offline=false;
        Assert.True(await Pass());
        Assert.Equal(2,credits.Count);
        Assert.NotEqual(credits[first],credits[second]);
        Assert.Null(TowerWatchWorker.Due(row,utc));
        Assert.Equal(2,advances);
    }

    [Fact]
    public async Task DueTowerUsesConfirmedGuardsOnceAndKeepsTheCurrentRepair()
    {
        var utc=new DateTime(2026,2,3,0,0,0,DateTimeKind.Utc);
        var site=CrossTimeManager.ParkProjectId("wood");
        int wave=WorldJourney.RaidWindow(site,utc);
        var tower=new ParkStarTower {PlaceId="wood",Level=2,ParkLatitude=10,ParkLongitude=11,
            RaidWindow=wave-1,TowerDamage=200};
        var row=new STARNETHolon(HolonType.Portal){Id=site,CreatedByAvatarId=Guid.NewGuid(),
            IsPublic=false,MetaData=new Dictionary<string,object>()};
        row.MetaData[ParkStarTower.Key]=JsonConvert.SerializeObject(tower);
        Assert.NotNull(TowerWatchWorker.Due(row,utc));
        row.IsPublic=true;
        Assert.Null(TowerWatchWorker.Due(row,utc));
        row.IsPublic=false;
        row.Id=Guid.NewGuid();
        Assert.Null(TowerWatchWorker.Due(row,utc));
        row.Id=site;
        tower.TowerDamage=100;
        row.MetaData[ParkStarTower.Key]=JsonConvert.SerializeObject(tower);
        int writes=0;
        Task<bool> Save(string json)
        {
            writes++;
            row.MetaData[ParkStarTower.Key]=json;
            return Task.FromResult(true);
        }
        var fresh=TowerWatchWorker.Due(row,utc);
        Assert.False(await TowerWatchWorker.Advance(fresh,site,utc,_=>Task.FromResult(-1),Save));
        Assert.Equal(wave-1,fresh.RaidWindow);
        Assert.True(await TowerWatchWorker.Advance(fresh,site,utc,guards=>{
            Assert.Single(guards);
            guards[wave]=32;
            return Task.FromResult(28);
        },Save));
        var saved=JsonConvert.DeserializeObject<ParkStarTower>((string)row.MetaData[ParkStarTower.Key]);
        tower.ResolveRaids(site,utc,new Dictionary<int,int>{{wave,32}});
        Assert.Equal(tower.TowerDamage,saved.TowerDamage);
        Assert.Equal(tower.RaidReport,saved.RaidReport);
        Assert.Equal(28,saved.VillageGuard);
        Assert.Null(TowerWatchWorker.Due(row,utc));
        Assert.False(await TowerWatchWorker.Advance(saved,site,utc,_=>throw new Exception(),Save));
        Assert.Equal(1,writes);
    }
}

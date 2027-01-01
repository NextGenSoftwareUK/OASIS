using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OGEngine.Shared;
using Xunit;

public class VillageWatchTests
{
    [Fact]
    public void RowanSharesTheVillageBallotAndOnlyProtectsStaffedDefences()
    {
        var tower=new ParkStarTower {Level=10,VillageGuard=4};
        var now=DateTime.UtcNow;
        var first=Guid.NewGuid();
        foreach(var path in new[]{"RowanShield","RowanScout","RowanWard","RowanWard","RowanWard"})
        {
            tower.Research(first,Guid.NewGuid(),path,tower.Revision,now);
            tower.Research(Guid.NewGuid(),Guid.NewGuid(),path,tower.Revision,now);
            now=now.AddDays(1);
            tower.SettleVote(now);
        }
        Assert.False(tower.CanRank("RowanWard"));
        Assert.Equal(5,tower.PointsSpent);
        Assert.Equal(11,tower.PatrolBlock(false));
        Assert.Equal(25,tower.PatrolBlock(true));
        tower.VillageGuard=0;
        Assert.Equal(0,tower.PatrolBlock(true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NightPatrolDoesNotTrainOnPreviewOrReplay(bool boss)
    {
        var now=new DateTime(2027,1,1,12,0,0,DateTimeKind.Utc);
        var site=Guid.Parse("0356b739-e23b-4bd7-b5e0-69eb62686009");
        int wave=0;
        for(int i=0;i<365;i++,now=now.AddDays(1))
        {
            wave=WorldJourney.RaidWindow(site,now);
            if(WorldJourney.IsBoss(site,wave)==boss && WorldJourney.RaidRoll(site,wave,5)%100<60) break;
        }
        Assert.Equal(boss,WorldJourney.IsBoss(site,wave));
        var tower=new ParkStarTower {Level=1,RaidWindow=wave-1,WatchExperience=9};
        var guards=new Dictionary<int,int>{{wave,4}};
        Assert.Equal(500-(boss?100:40)+5,tower.PreviewRaidHp(site,now,guards));
        Assert.Equal(9,tower.WatchExperience);
        tower.ResolveRaids(site,now,guards);
        Assert.Equal((boss?100:40)-5,tower.TowerDamage);
        Assert.Contains("Rowan Lv 2 saved 5 HP",tower.RaidReport);
        tower.ResolveRaids(site,now,guards);
        Assert.Equal(boss?11:10,tower.WatchExperience);
        Assert.Equal(7,tower.WatchBlock);

        var fragile=new ParkStarTower {Level=1,RaidWindow=wave-1,TowerDamage=499};
        fragile.ResolveRaids(site,now,guards);
        Assert.Equal(0,fragile.Hp);
        Assert.DoesNotContain("saved",fragile.RaidReport);

        var unattended=new ParkStarTower {Level=1,RaidWindow=wave-12,VillageGuard=4};
        unattended.ResolveRaids(site,now);
        Assert.InRange(unattended.WatchExperience,2,4);
        Assert.Equal(2,unattended.RaidReport.Split('\n').Length);
    }

    [Fact]
    public void BrokenDefencesStandDownAndVeteransCapAtTen()
    {
        var tower=new ParkStarTower {Level=1,WatchExperience=int.MaxValue};
        Assert.Equal(0,tower.WatchBlock);
        tower.VillageGuard=1;
        Assert.Equal(23,tower.WatchBlock);
        tower.TowerDamage=500;
        Assert.Equal(0,tower.WatchBlock);
    }
}

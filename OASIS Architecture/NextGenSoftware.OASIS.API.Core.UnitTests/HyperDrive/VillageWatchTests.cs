using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OGEngine.Shared;
using Xunit;

public class VillageWatchTests
{
    [Theory]
    [InlineData(0,100,0,40,100)]
    [InlineData(4,100,0,25,85)]
    [InlineData(4,0,0,35,95)]
    [InlineData(4,100,490,10,10)]
    [InlineData(4,100,500,0,0)]
    public void ParkForecastUsesActiveGuardsAndRemainingHp(int protection,int health,int damage,int normal,int boss)
    {
        var now=DateTime.UtcNow;
        var visit=new PlaceVisitRecord{Id=Guid.NewGuid(),Category="Park",PlaceId="watch-test",VisitedUtc=now};
        var tower=new ParkStarTower{PlaceId=visit.PlaceId,Level=1,TowerDamage=damage,VillageGuard=protection,
            HealerHp=health,HealerXp=10,Specialties=new(){["HealerJoin"]=1,["HealerWeapon"]=1}};
        var request=new CrossTimeCommand{Action="ParkTower",VisitId=visit.Id,OperationId=Guid.NewGuid()};
        var board=CrossTimeManager.ParkTurn(tower,Guid.NewGuid(),request,visit,true,now).ParkTower;
        Assert.Equal(normal,board.MonsterBreachDamage);
        Assert.Equal(boss,board.BossBreachDamage);
        Assert.Equal(damage,tower.TowerDamage);
        Assert.Equal(health,tower.HealerHp);
        Assert.Equal(10,tower.HealerXp);
    }

    [Theory]
    [InlineData("Ranger",3)]
    [InlineData("Healer",5)]
    public void VillageGearRequiresPatrolsAndVotesWithoutSpendingTraining(string role,int bonus)
    {
        var tower=new ParkStarTower {Level=1,VillageGuard=4,PowerRanks=1,RangerXp=10,HealerXp=10};
        var now=DateTime.UtcNow;
        string weapon=role+"Weapon",charm=role+"Charm";
        Assert.False(tower.CanVote(weapon));
        tower.Specialties[role+"Join"]=1;
        int Cover()=>role=="Ranger"?tower.RangerCover:tower.HealerCover;
        int before=Cover(),training=tower.TrainingLeft(role);
        Assert.True(tower.CanVote(weapon));
        Assert.False(tower.CanVote(charm));
        foreach(var voter in new[]{Guid.NewGuid(),Guid.NewGuid()})
            tower.Research(voter,Guid.NewGuid(),weapon,tower.Revision,now);
        Assert.Equal(before,Cover());
        tower.SettleVote(now.AddDays(1));
        Assert.Equal(before+bonus,Cover());
        Assert.False(tower.CanVote(weapon));
        Assert.Equal(training,tower.TrainingLeft(role));
        Assert.Equal(1,tower.PointsSpent);
        tower.RangerXp=tower.HealerXp=30;
        Assert.True(tower.CanVote(charm));
        tower.RangerHp=tower.HealerHp=0;
        Assert.Equal(0,Cover());
    }

    [Fact]
    public void GuardSpecialitiesNeedGearAndStopWhenResting()
    {
        var tower=new ParkStarTower {Level=1,VillageGuard=4,RangerXp=35,HealerXp=35,
            Specialties=new() {["RangerJoin"]=1,["HealerJoin"]=1,["RangerGear"]=1,
                ["HealerGear"]=1,["RangerSkill"]=3,["HealerSkill"]=3}};
        Assert.Equal(16,tower.RangerCover);
        Assert.Equal(16,tower.HealerCover);
        foreach(var role in new[]{"Ranger","Healer"})
        {
            tower.Specialties[role+"Gear"]=2;
            Assert.Equal(0,tower.TrainingLeft(role));
        }
        Assert.Equal(20,tower.RangerCover);
        Assert.Equal(22,tower.HealerCover);
        foreach(var role in new[]{"Ranger","Healer"})
        {
            tower.Specialties[role+"Skill"]=1;
            tower.Specialties[role+"Spell"]=2;
        }
        Assert.Equal(15,tower.PatrolBlock(true)-tower.PatrolBlock(false));
        tower.RangerHp=tower.HealerHp=0;
        Assert.Equal(0,tower.PatrolBlock(true)-tower.PatrolBlock(false));
        Assert.Equal(0,tower.HealerCover);
    }

    [Fact]
    public void RecruitsUseSeparateBudgetsAndRequireTeamApproval()
    {
        var tower=new ParkStarTower {Level=1,VillageGuard=4,PowerRanks=1};
        var now=DateTime.UtcNow;
        var a=Guid.NewGuid();
        var b=Guid.NewGuid();
        void Ballot(string first,string second)
        {
            tower.Research(a,Guid.NewGuid(),first,tower.Revision,now);
            tower.Research(b,Guid.NewGuid(),second,tower.Revision,now);
            now=now.AddDays(1);
            tower.SettleVote(now);
        }
        Ballot("RangerJoin","HealerJoin");
        Assert.Equal(0,tower.GuardLevel("Ranger"));
        Assert.False(tower.CanVote("RangerGear"));
        Ballot("RangerJoin","RangerJoin");
        Assert.Equal(1,tower.GuardLevel("Ranger"));
        Assert.False(tower.CanVote("HealerJoin"));
        Assert.False(tower.CanVote("RangerJoin"));
        Assert.False(tower.CanVote("RangerSpell"));
        Ballot("RangerSkill","RangerSkill");
        Assert.Equal(5,tower.RangerCover);
        Assert.False(tower.CanVote("RangerGear"));
        tower.WatchExperience=10;
        tower.RangerXp=5;
        Ballot("HealerJoin","HealerJoin");
        Ballot("RangerSpell","RangerSpell");
        Assert.Equal(1,tower.PointsSpent);
        Assert.Equal(0,tower.TrainingLeft("Ranger"));
        Assert.Equal(1,tower.TrainingLeft("Healer"));
        Assert.Equal(13,tower.PatrolBlock(true));
        Assert.Equal(10,tower.PatrolBlock(false));
        tower.VillageGuard=0;
        Assert.Equal(0,tower.PatrolBlock(true));
        Assert.Equal(0,tower.RangerCover);
    }

    [Fact]
    public void OfflineRecruitsRestAndHealWithoutPreviewOrReplaySideEffects()
    {
        var now=new DateTime(2027,1,1,12,0,0,DateTimeKind.Utc);
        var site=Guid.Parse("0356b739-e23b-4bd7-b5e0-69eb62686009");
        int wave=0;
        for(int i=0;i<365;i++,now=now.AddDays(1))
        {
            wave=WorldJourney.RaidWindow(site,now);
            if(WorldJourney.IsBoss(site,wave) && WorldJourney.RaidRoll(site,wave,5)%100<60) break;
        }
        var tower=new ParkStarTower {Level=1,RaidWindow=wave-1,WatchExperience=10,RangerHp=10,
            HealerXp=5,Specialties=new() {["RangerJoin"]=1,["HealerJoin"]=1,["HealerSkill"]=1,
                ["HealerSpell"]=1,["RangerGear"]=1}};
        var guards=new Dictionary<int,int>{{wave,4}};
        var spring=new ParkStarTower {Level=1,RaidWindow=wave-1,WatchExperience=10,
            HealerXp=35,Specialties=new() {["RangerJoin"]=1,["HealerJoin"]=1,["HealerSkill"]=1,
                ["HealerSpell"]=2,["HealerGear"]=2}};
        spring.ResolveRaids(site,now,guards);
        Assert.Equal(75,spring.RangerHp);
        Assert.Equal(85,spring.HealerHp);
        var preview=tower.PreviewRaidHp(site,now,guards);
        Assert.Equal(10,tower.RangerHp);
        Assert.Equal(100,tower.HealerHp);
        Assert.Equal(5,tower.HealerXp);
        tower.ResolveRaids(site,now,guards);
        Assert.Equal(preview,tower.Hp);
        Assert.Equal(0,tower.RangerHp);
        Assert.Equal(65,tower.HealerHp);
        Assert.Equal(2,tower.RangerXp);
        Assert.Equal(7,tower.HealerXp);
        Assert.Equal(0,tower.RangerCover);
        tower.ResolveRaids(site,now,guards);
        Assert.Equal(0,tower.RangerHp);
        tower.RaidWindow=wave-1;
        tower.ResolveRaids(site,now,guards);
        Assert.Equal(100,tower.RangerHp);
        Assert.Equal(2,tower.RangerXp);
        Assert.Contains("Pip rested",tower.RaidReport);
    }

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
        var legacy=new ParkStarTower {Level=1,RaidWindow=wave-1,WatchExperience=9,VillageGuard=4};
        var missing=new Dictionary<int,int>();
        int forecast=legacy.PreviewRaidHp(site,now,missing);
        Assert.Equal(500-(boss?100:40)+5,forecast);
        Assert.Equal(forecast,legacy.PreviewRaidHp(site,now,null));
        Assert.Equal(wave-1,legacy.RaidWindow);
        Assert.Equal(9,legacy.WatchExperience);
        Assert.Equal(500,legacy.Hp);
        legacy.ResolveRaids(site,now,missing);
        Assert.Equal(forecast,legacy.Hp);
        Assert.Equal(forecast,legacy.PreviewRaidHp(site,now,missing));
        Assert.Equal(500-(boss?100:40)+5,tower.PreviewRaidHp(site,now,guards));
        Assert.Equal(9,tower.WatchExperience);
        tower.ResolveRaids(site,now,guards);
        Assert.Equal((boss?100:40)-5,tower.TowerDamage);
        Assert.Contains("Rowan Lv 2",tower.RaidReport);
        Assert.Contains("Patrol saved 5 HP",tower.RaidReport);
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
        Assert.Equal("NeedsDefences",tower.PatrolState);
        tower.VillageGuard=1;
        Assert.Equal("Active",tower.PatrolState);
        Assert.Equal(23,tower.WatchBlock);
        tower.TowerDamage=500;
        Assert.Equal("TowerDown",tower.PatrolState);
        Assert.Equal(0,tower.WatchBlock);
        tower.Level=0;
        Assert.Equal("Building",tower.PatrolState);
    }
}

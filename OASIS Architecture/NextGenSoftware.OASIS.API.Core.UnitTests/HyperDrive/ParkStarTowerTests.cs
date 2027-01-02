using System;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Common;

public class ParkStarTowerTests
{
    [Fact]
    public void UpgradesRespectDamageResourcesBranchAndReplay()
    {
        for(int i=0;i<3;i++)
        {
            var j=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=Guid.NewGuid()};
            string action="upgrade/"+i+"/1";
            var op=Guid.NewGuid();
            j.Workshop[0]=j.Workshop[2]=j.Workshop[3]=6;
            Assert.False(j.Apply(action,0,op));
            j.Workshop[7+i]=1;
            j.VillageDamage[24+i]=150;
            Assert.False(j.Apply(action,0,op));
            j.VillageDamage[24+i]=0;
            Assert.True(j.Apply(action,0,op));
            Assert.True(j.Apply(action,0,op));
            Assert.Equal(225,j.Hp(24+i));
            Assert.Equal(4,j.Workshop[0]);
            Assert.False(j.Apply("upgrade/"+i+"/2",1,Guid.NewGuid()));
            Assert.True(j.Apply(action,1,Guid.NewGuid()));
            Assert.Equal(300,j.MaxHp(24+i));
            Assert.Equal(0,j.Workshop[3]);
            Assert.False(j.Apply(action,2,Guid.NewGuid()));
            Assert.True(j.Valid());
        }
        var state=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=Guid.NewGuid()};
        state.Workshop[0]=state.Workshop[2]=state.Workshop[3]=6;
        state.Workshop[8]=1;
        Assert.True(state.Apply("upgrade/1/2",0,Guid.NewGuid()));
        Assert.True(state.Apply("gather/mine",1,Guid.NewGuid()));
        Assert.Equal(6,state.Workshop[3]);
        state.VillageDamage[25]=150;
        Assert.True(state.Apply("gather/mine",2,Guid.NewGuid()));
        Assert.Equal(7,state.Workshop[3]);
        state.StationPaths[1]=5;
        Assert.False(state.Valid());
    }

    [Fact]
    public void LinkedStationsBelongToOneJourneyAndCannotDuplicateSupplies()
    {
        var owner=Guid.NewGuid();
        var site=Guid.NewGuid();
        var journey=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=site,PlotEast=3};
        string Link(int station,Guid village,int east=3)=>NextGenSoftware.OGEngine.Shared.WorldJourney
            .PlotAction(station,village,east,0).Replace("craft/","align/");
        Assert.False(journey.Apply(Link(1,site),0,Guid.NewGuid()));
        journey.Workshop[7]=journey.Workshop[8]=journey.Workshop[9]=1;
        for(int station=1;station<=3;station++)
        {
            journey.VillageDamage[23+station]=150;
            Assert.False(journey.Apply(Link(station,site),0,Guid.NewGuid()));
            Assert.Equal(0,journey.LinkedStations);
            journey.VillageDamage[23+station]=0;
        }
        var before=(int[])journey.Workshop.Clone();
        Assert.False(journey.Apply(Link(4,site),0,Guid.NewGuid()));
        Assert.False(journey.Apply(Link(1,site,4),0,Guid.NewGuid()));
        Assert.False(journey.Apply(Link(1,Guid.NewGuid()),0,Guid.NewGuid()));
        var op=Guid.NewGuid();
        Assert.True(journey.Apply(Link(1,site),0,op));
        Assert.True(journey.Apply(Link(1,site),0,op));
        Assert.False(journey.Apply(Link(1,site),1,Guid.NewGuid()));
        Assert.False(journey.Apply(Link(2,site),0,Guid.NewGuid()));
        Assert.True(journey.Apply(Link(2,site),1,Guid.NewGuid()));
        Assert.True(journey.Apply(Link(3,site),2,Guid.NewGuid()));
        Assert.Equal(7,journey.LinkedStations);
        Assert.Equal(before,journey.Workshop);
        var restored=JsonConvert.DeserializeObject<NextGenSoftware.OGEngine.Shared.WorldJourney>(JsonConvert.SerializeObject(journey));
        var id=journey.LinkedBuildingId(owner,1);
        Assert.NotEqual(Guid.Empty,id);
        Assert.Equal(id,restored.LinkedBuildingId(owner,1));
        Assert.NotEqual(id,restored.LinkedBuildingId(owner,2));
        Assert.NotEqual(id,restored.LinkedBuildingId(Guid.NewGuid(),1));
        restored.Workshop[7]=0;
        Assert.False(restored.Valid());
    }

    [Fact]
    public void StrongerWallsLowerBreachRiskAndReplayedRaidsAndRepairsDoNotDoubleSpend()
    {
        var site=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var state=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=site};
        state.Workshop[7]=1;
        int open=state.BreachChance(false);
        state.Fortifications[0]=1;
        int wall=state.BreachChance(false);
        state.Fortifications[0]=2;
        Assert.True(open>wall && wall>state.BreachChance(false));
        Assert.True(state.BreachChance(true)>state.BreachChance(false));
        state.ResolveRaids(now);
        Assert.Empty(state.RaidReport);
        state.ResolveRaids(now.AddDays(9));
        var waves=state.RaidReport.Split('\n');
        Assert.Equal(2,waves.Length);
        Assert.All(waves, wave=>Assert.Matches("^(Boss|Monsters) (held back|broke through)",wave));
        var next=JsonConvert.DeserializeObject<NextGenSoftware.OGEngine.Shared.WorldJourney>(JsonConvert.SerializeObject(state));
        next.LastRaid=NextGenSoftware.OGEngine.Shared.WorldJourney.RaidWindow(site,now.AddDays(10))-1;
        next.ResolveRaids(now.AddDays(10));
        Assert.DoesNotContain("\n",next.RaidReport);
        var snapshot=JsonConvert.SerializeObject(state);
        state.ResolveRaids(now.AddDays(9));
        Assert.Equal(snapshot,JsonConvert.SerializeObject(state));
        state.VillageDamage[0]=85;
        state.Workshop[0]=state.Workshop[2]=1;
        var op=Guid.NewGuid();
        Assert.True(state.Apply("mend/00",0,op));
        Assert.True(state.Apply("mend/00",0,op));
        Assert.Equal(35,state.VillageDamage[0]);
        Assert.False(state.Apply("mend/00",1,Guid.NewGuid()));
        var tower=new ParkStarTower{Level=1,PlaceId="oak"};
        tower.ResolveRaids(site,now);
        tower.VillageGuard=state.Protection();
        Assert.True(tower.BreachChance(false)<open);
        tower.ResolveRaids(site,now.AddDays(9));
        Assert.InRange(tower.TowerDamage,0,200);
        var revision=tower.Revision;
        tower.ResolveRaids(site,now.AddDays(9));
        Assert.Equal(revision,tower.Revision);
        tower.TowerDamage=500;
        tower.MendTower(op,revision);
        tower.MendTower(op,revision);
        Assert.Equal(100,tower.Hp);
        Assert.Equal(500,tower.MaxHp);
    }

    [Fact]
    public void TowerPreviewUsesVillageWallsAndPreservesGuardAndRevision()
    {
        var site=Guid.Parse("cdd3bdcb-2373-4718-aeef-c8771264a132");
        var start=new DateTime(2026,12,20,12,0,0,DateTimeKind.Utc);
        var tower=new ParkStarTower{Level=1,PlaceId="oak",Revision=7};
        tower.ResolveRaids(site,start);
        tower.RaidWardens.Add(Guid.NewGuid());
        int original=tower.RaidWindow;
        var now=start.AddDays(2);
        var guards=tower.PendingGuards(site,now);
        Assert.Equal(2,guards.Count);
        guards[original+1]=85;
        int preview=tower.PreviewRaidHp(site,now,guards);
        Assert.Equal(500,tower.Hp);
        Assert.Equal(7,tower.Revision);
        Assert.Equal(0,tower.VillageGuard);
        Assert.Equal(original,tower.RaidWindow);
        Assert.Single(tower.RaidWardens);
        Assert.Empty(tower.RaidReport);
        Assert.Equal(preview,tower.PreviewRaidHp(site,now,guards));
        tower.ResolveRaids(site,now,guards);
        Assert.Equal(tower.Hp,preview);
        Assert.True(preview<500);
    }

    [Fact]
    public void SharedTowerReportsBothWavesInOrderWithoutRepeatingOldHits()
    {
        var site=Guid.Parse("cdd3bdcb-2373-4718-aeef-c8771264a132");
        var now=new DateTime(2026,12,20,12,0,0,DateTimeKind.Utc);
        var tower=new ParkStarTower{Level=1,PlaceId="oak"};
        tower.ResolveRaids(site,now);
        int first=tower.RaidWindow+1;
        tower.ResolveRaids(site,now.AddDays(9));
        var report=tower.RaidReport;
        var waves=report.Split('\n');
        Assert.Equal(2,waves.Length);
        for(int i=0;i<2;i++)
            Assert.StartsWith(NextGenSoftware.OGEngine.Shared.WorldJourney.IsBoss(site,first+i)?"Boss":"Monsters",waves[i]);
        tower.ResolveRaids(site,now.AddDays(9));
        Assert.Equal(report,tower.RaidReport);
        tower.RaidWindow=NextGenSoftware.OGEngine.Shared.WorldJourney.RaidWindow(site,now.AddDays(10))-1;
        tower.ResolveRaids(site,now.AddDays(10));
        Assert.DoesNotContain("\n",tower.RaidReport);
    }

    [Fact]
    public void VillageSupportIsLocalCappedAndCannotSkipAPlayersCast()
    {
        var now=DateTime.UtcNow;
        var site=Guid.NewGuid();
        var state=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=site};
        state.Workshop[7]=1;
        state.Fortifications=new[]{2,3,4,1,2,3,4,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0};
        var m=new HarmonyArenaManager.Match{Mode="Restore",Begun=true,Until=now.AddMinutes(10),
            BeamSite=site,BeamLevel=1,NextBeamUtc=now,Energy=70};
        for(int i=0;i<3;i++)
        {
            var side=new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),Elements=new[]{"Fire"}};
            HarmonyArenaManager.BindVillage(side,state);
            m.Players.Add(side);
        }
        for(int i=0;i<6;i++) Assert.Equal(2,HarmonyArenaManager.VillageRank(m,i));
        m.Players[0].VillageSite=Guid.NewGuid();
        m.Players[1].VillageSite=Guid.NewGuid();
        Assert.Equal(1,HarmonyArenaManager.VillageRank(m,0));
        Assert.Equal(28d,HarmonyArenaManager.VillageDelay(m));
        var turn=JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(JsonConvert.SerializeObject(m));
        HarmonyArenaManager.Move(turn,0,"Love & Light",now);
        Assert.Equal(64,turn.Energy);
        Assert.Contains("Roots healed 3",turn.Message);
        Assert.Contains("Mirror cleared 1",turn.Message);
        Assert.Equal(7,HarmonyArenaManager.StarBeam(m,now,90));
        Assert.Equal(8,HarmonyArenaManager.StarBeam(m,now.AddSeconds(28),35));
        Assert.Equal(0,HarmonyArenaManager.StarBeam(m,now.AddSeconds(56),1));
        m.Mode="Duel";
        Assert.Equal(0,HarmonyArenaManager.VillageRank(m,0));
        m.Mode="Restore"; m.BeamSite=Guid.Empty;
        Assert.Equal(0,HarmonyArenaManager.VillageRank(m,0));
    }

    [Fact]
    public void WallsRequireContinuousLightAndEachCornerNeedsItsOwnTwoWalls()
    {
        bool Lit(double radius)=>NextGenSoftware.OGEngine.Shared.WorldJourney.LitSegment(0,0,60,0,0.5,
            new[]{(60d,0d,radius),(0d,0d,radius)});
        Assert.False(Lit(30));
        Assert.False(Lit(30.49));
        Assert.True(Lit(30.5));
        Assert.True(Lit(35));
        Assert.False(Lit(double.NaN));
        var state=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=Guid.NewGuid()};
        state.Workshop[7]=1;
        state.Workshop[0]=state.Workshop[2]=state.Workshop[3]=state.Workshop[4]=10;
        bool Turn(string command)=>state.Apply(command,state.Revision,Guid.NewGuid());
        Assert.False(Turn("fort/24/0"));
        Assert.False(Turn("fort/04/0"));
        Assert.False(Turn("fort/00/1"));
        Assert.True(Turn("fort/00/0"));
        Assert.False(Turn("fort/04/0"));
        Assert.True(Turn("fort/03/0"));
        Assert.True(Turn("fort/04/0"));
        Assert.True(Turn("fort/04/2"));
        Assert.False(Turn("fort/04/1"));
        Assert.Equal(3,state.Fortifications[4]);
        Assert.Equal(1,state.Fortifications[0]);
        Assert.Equal(4,state.Workshop[0]);
        Assert.Equal(8,state.Workshop[3]);
        Assert.True(state.Valid());
    }

    [Fact]
    public void CoreCareNeedsTwoHelpersAndUsesOneSharedKitOnThirdRecharge()
    {
        var a=Guid.NewGuid();var b=Guid.NewGuid();var core=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var t=new ParkStarTower{PlaceId="oak",Level=1,InstalledCore=core,ParkLatitude=5,ParkLongitude=12};
        t.Stones[core]=new("AtlanteanCore",0,0);
        t.ResolveCore(now);
        t.NoteLight(now);
        Assert.Equal(now.AddDays(30),t.CoreUntil);
        Assert.Throws<InvalidOperationException>(()=>t.Care(a,Guid.NewGuid(),t.Revision,now,1));
        for(int cycle=1;cycle<=3;cycle++)
        {
            now=t.CoreUntil;
            t.ResolveCore(now);
            Assert.True(t.CoreDark);
            Assert.Equal(0,t.ActivePoint().ExtraLight);
            Assert.Equal(0,t.BeamBoost);
            var op=Guid.NewGuid();
            int revision=t.Revision;
            t.Care(a,op,revision,now,1);
            t.Care(a,op,revision,now,1);
            Assert.Single(t.CoreHelpers);
            Assert.Throws<InvalidOperationException>(()=>t.Care(b,Guid.NewGuid(),revision,now,1));
            t.Care(a,Guid.NewGuid(),t.Revision,now,1);
            Assert.Throws<InvalidOperationException>(()=>t.Care(a,Guid.NewGuid(),t.Revision,now,1));
            if(cycle==3) Assert.Throws<InvalidOperationException>(()=>t.Care(b,Guid.NewGuid(),t.Revision,now,0));
            t.Care(b,Guid.NewGuid(),t.Revision,now,1);
            t.NoteLight(now);
            Assert.Equal(100,t.ActivePoint().ExtraLight);
            Assert.Equal(2,t.BeamBoost);
            Assert.Equal(0,t.LightHistory[t.LightHistory.Count-1].Earned);
            Assert.Equal(cycle/3,t.KitsUsed);
        }
        t.ResolveCore(t.CoreUntil.AddDays(7));
        Assert.Equal(Guid.Empty,t.InstalledCore);
        Assert.Equal("Empty",t.SocketState("AtlanteanCore",true));
        Assert.Equal(1,t.KitsUsed);
        Assert.Equal(1,t.Level);
        var replacement=Guid.NewGuid();
        t.Stones[replacement]=new("AtlanteanCore",0,0);
        t.Install(Guid.NewGuid(),"InstallCore",t.Revision,now.AddDays(38));
        Assert.Equal(replacement,t.InstalledCore);
        Assert.Equal(0,t.CoreCycles);
    }

    [Fact]
    public void StockingTheVillageConsumesOneKitOnceAndRequiresTheSavedPlot()
    {
        var site=Guid.NewGuid();
        var state=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=site};
        string Stock(Guid id,int east=0)=>NextGenSoftware.OGEngine.Shared.WorldJourney.PlotAction(5,id,east,0).Replace("craft/","stock/");
        var op=Guid.NewGuid();
        state.Workshop[7]=1;
        Assert.False(state.Apply(Stock(site),0,op));
        state.Workshop[11]=2;
        Assert.False(state.Apply(Stock(Guid.NewGuid()),0,op));
        Assert.False(state.Apply(Stock(site,1),0,op));
        Assert.True(state.Apply(Stock(site),0,op));
        Assert.True(state.Apply(Stock(site),0,op));
        Assert.Equal(1,state.Workshop[11]);
        Assert.Equal(1,state.DonatedKits);
        Assert.True(state.Valid());
        Assert.False(state.Apply(Stock(site),0,Guid.NewGuid()));
        Assert.True(state.Apply(Stock(site),1,Guid.NewGuid()));
        Assert.Equal(2,state.DonatedKits);
        Assert.False(state.Apply(Stock(site),2,Guid.NewGuid()));
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public void ScheduledRaidRewardsOnlySignedUpPlayersOnceWhenTowerTakesNoDamage(bool boss,bool breach)
    {
        var site=Guid.Parse("9be752b1-a34e-4118-9a26-ebe913afc311");
        var first=Guid.NewGuid();
        var second=Guid.NewGuid();
        int wave=1479001;
        while(NextGenSoftware.OGEngine.Shared.WorldJourney.IsBoss(site,wave)!=boss ||
            (NextGenSoftware.OGEngine.Shared.WorldJourney.RaidRoll(site,wave,5)%100<(boss?85:65))!=breach) wave++;
        var due=new DateTime((wave*720L+NextGenSoftware.OGEngine.Shared.WorldJourney.RaidRoll(site,wave,3)%720)*TimeSpan.TicksPerMinute,DateTimeKind.Utc);
        var tower=new ParkStarTower{Level=1,RaidWindow=wave-1};
        tower.GuardRaid(site,first,Guid.NewGuid(),0,due.AddMinutes(-1));
        tower.GuardRaid(site,second,Guid.NewGuid(),1,due.AddMinutes(-1));
        int forecast=tower.PreviewRaidHp(site,due,null);
        Assert.Empty(tower.WaveDrops);
        var replay=Newtonsoft.Json.JsonConvert.DeserializeObject<ParkStarTower>(Newtonsoft.Json.JsonConvert.SerializeObject(tower));
        tower.ResolveRaids(site,due);
        Assert.Equal(forecast,tower.Hp);
        Assert.Empty(tower.RaidWardens);
        if(breach) { Assert.Empty(tower.WaveDrops); return; }
        Assert.Equal(2,tower.WaveDrops.Count);
        Assert.Contains(tower.WaveDrops.Values,d=>d.Actor==first);
        Assert.Contains(tower.WaveDrops.Values,d=>d.Actor==second);
        Assert.All(tower.WaveDrops.Values,d=>Assert.Equal(boss?25:10,d.Coins));
        replay.ResolveRaids(site,due.AddDays(2));
        Assert.Equal(2,replay.WaveDrops.Count);
        foreach(var pair in tower.WaveDrops) Assert.Equal(pair.Value.Actor,replay.WaveDrops[pair.Key].Actor);
        tower.WaveDrops.Clear();
        tower.ResolveRaids(site,due.AddDays(2));
        Assert.Empty(tower.WaveDrops);
    }

    [Fact]
    public void WardensProtectOnlyOneWaveAndOnlyDuringTheWarning()
    {
        var site=Guid.Parse("9be752b1-a34e-4118-9a26-ebe913afc311");
        var actor=Guid.NewGuid();
        var op=Guid.NewGuid();
        var tower=new ParkStarTower{Level=1,RaidWindow=1479000};
        var wave=tower.RaidWindow+1;
        var due=new DateTime((wave*720L+NextGenSoftware.OGEngine.Shared.WorldJourney.RaidRoll(site,wave,3)%720)*TimeSpan.TicksPerMinute,DateTimeKind.Utc);
        var start=due.AddMinutes(-5);
        Assert.False(tower.CanGuardRaid(site,actor,start.AddTicks(-1)));
        Assert.False(tower.CanGuardRaid(site,actor,due));
        tower.GuardRaid(site,actor,op,0,start);
        tower.GuardRaid(site,actor,op,0,start);
        Assert.Equal(1,tower.Revision);
        Assert.Throws<InvalidOperationException>(()=>tower.GuardRaid(site,actor,Guid.NewGuid(),1,start));
        Assert.Throws<InvalidOperationException>(()=>tower.GuardRaid(site,Guid.NewGuid(),Guid.NewGuid(),0,start));
        tower.GuardRaid(site,Guid.NewGuid(),Guid.NewGuid(),1,start);
        Assert.Equal(65,tower.BreachChance(false));
        Assert.Equal(85,tower.BreachChance(true));
        tower.ResolveRaids(site,due);
        Assert.Empty(tower.RaidWardens);
        Assert.Equal(75,tower.BreachChance(false));
        Assert.Equal(95,tower.BreachChance(true));
    }

    [Fact]
    public void RaidGuardHistorySeparatesDamageFromLaterRepairs()
    {
        var site=Guid.Parse("9be752b1-a34e-4118-9a26-ebe913afc311");
        var now=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
        var state=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=site};
        state.Workshop[7]=1;
        state.Fortifications[0]=1;
        state.ResolveRaids(now);
        int first=state.LastRaid+1;
        while(NextGenSoftware.OGEngine.Shared.WorldJourney.RaidRoll(site,first,5)%100<95) first++;
        state.LastRaid=first-1;
        state.VillageDamage[0]=49;
        var later=now.AddHours(12*(first-NextGenSoftware.OGEngine.Shared.WorldJourney.RaidWindow(site,now)+3));
        var history=JourneyManager.GuardHistory(null,state,later);
        Assert.Equal(4,history[first]);
        Assert.Equal(2,history[first+1]);
        JourneyManager.RecordGuard(history,state.LastRaid+1,4);
        Assert.Equal(2,history[first+1]);
        var tower=new ParkStarTower{Level=1,RaidWindow=first-1};
        var waves=tower.PendingGuards(site,later);
        Assert.Equal(2,waves.Count);
        var actor=Guid.NewGuid();
        state.VillageDamage[0]=0;
        var row=new NextGenSoftware.OASIS.API.Core.Holons.STARNETHolon(NextGenSoftware.OASIS.API.Core.Enums.HolonType.Custom){
            Id=AvatarProgressionManager.SourceId(actor,true),ParentHolonId=actor,CreatedByAvatarId=actor,
            IsPublic=false,CustomHolonType=JourneyManager.Kind,
            MetaData=new System.Collections.Generic.Dictionary<string,object>{
                {"payload",JsonConvert.SerializeObject(state)},{JourneyManager.GuardKey,JsonConvert.SerializeObject(history)}}};
        var stock=JourneyManager.VillageStock(site,new[]{row,row},waves,later);
        Assert.Equal(4,stock.Protection);
        Assert.Equal(4,waves[first]);
        Assert.Equal(2,waves[first+1]);
        tower.ResolveRaids(site,later,waves);
        Assert.Equal(2,tower.VillageGuard);
        Assert.Empty(tower.PendingGuards(site,later));
    }

    [Fact]
    public void VillageServicesCombineOnlyVerifiedWorkshopStations()
    {
        var site=Guid.NewGuid();
        NextGenSoftware.OASIS.API.Core.Interfaces.IHolon Row(int slot,int damage=0)
        {
            var actor=Guid.NewGuid();
            var state=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=site,Revision=3,DonatedKits=slot==7?3:0};
            state.Workshop[slot]=1;
            if(slot>=7) state.VillageDamage[slot+17]=damage;
            return new NextGenSoftware.OASIS.API.Core.Holons.STARNETHolon(NextGenSoftware.OASIS.API.Core.Enums.HolonType.Custom){
                Id=AvatarProgressionManager.SourceId(actor,true),ParentHolonId=actor,CreatedByAvatarId=actor,
                IsPublic=false,CustomHolonType=JourneyManager.Kind,
                MetaData=new System.Collections.Generic.Dictionary<string,object>{{"payload",JsonConvert.SerializeObject(state)}}};
        }
        var damaged=JourneyManager.VillageStock(site,new[]{Row(7,150),Row(8,149),Row(9,150)});
        Assert.Equal(2,damaged.Services);
        Assert.Equal(5,damaged.Repairs);
        Assert.Equal(0,JourneyManager.VillageStock(site,new[]{Row(7,150),Row(7)}).Repairs);
        Assert.Equal(0,JourneyManager.VillageStock(site,new[]{Row(7),Row(7,150)}).Repairs);
        Assert.Equal(2,JourneyManager.VillageStock(site,new[]{Row(8,150)}).Repairs);
        Assert.Equal(0,JourneyManager.VillageStock(Guid.NewGuid(),new[]{Row(8,150)}).Repairs);
        Assert.Equal(3,damaged.Kits);
        Assert.Equal(5,JourneyManager.Services(site,new[]{Row(7,150),Row(7),Row(9,149)}));
        var build=new NextGenSoftware.OGEngine.Shared.WorldJourney{WorkshopSite=site};
        build.Workshop[7]=1;
        build.VillageDamage[24]=150;
        Assert.Equal("Repair Workshop",build.FortNeed(0,0));
        build.VillageDamage[24]=0;
        build.Fortifications[0]=build.Fortifications[3]=1;
        build.VillageDamage[3]=100;
        Assert.Equal("Repair adjoining walls",build.FortNeed(4,0));
        build.VillageDamage[3]=99;
        Assert.Equal("Gather wood and fibre",build.FortNeed(4,0));
        var rows=new[]{Row(7),Row(8),Row(9),Row(7),Row(6)};
        Assert.Equal(7,JourneyManager.Services(site,rows));
        Assert.Equal(6,JourneyManager.VillageStock(site,new[]{rows[0],rows[0],rows[3]}).Kits);
        Assert.Equal(0,JourneyManager.VillageStock(Guid.NewGuid(),rows).Kits);
        Assert.Equal(0,JourneyManager.Services(Guid.NewGuid(),rows));
        rows[1].IsPublic=true;
        rows[2].Id=Guid.NewGuid();
        Assert.Equal(1,JourneyManager.Services(site,rows));
    }

    [Fact]
    public void WorkshopNeedsRecentNatureVisitAtAnActiveVillage()
    {
        var now=DateTime.UtcNow;
        var visit=new PlaceVisitRecord{Id=Guid.NewGuid(),PlaceId="oak",Category="Park",VisitedUtc=now,Latitude=12,Longitude=15};
        var tower=new ParkStarTower{PlaceId="oak",ParkLatitude=12,ParkLongitude=15};
        var site=CrossTimeManager.ParkProjectId("oak");
        bool Allowed()=>JourneyManager.VillageFits(site,visit,tower,now,18,24,0);
        Assert.False(Allowed());
        tower.Level=1;
        foreach(var category in new[]{"Park","Forest","Woodland","Beach","Lake","River","Stream"})
        {
            visit.Category=category;
            Assert.True(Allowed());
            Assert.False(JourneyManager.VillageFits(site,visit,tower,now,19,24,0));
        }
        visit.Category="Cafe";
        Assert.False(Allowed());
        visit.Category="Park";
        visit.VisitedUtc=now.AddMinutes(-2);
        Assert.False(Allowed());
        visit.VisitedUtc=now;
        tower.ParkLongitude=16;
        Assert.False(Allowed());
    }

    [Fact]
    public async Task GearDeliveryUsesStableReceiptsAcrossLostAcknowledgements()
    {
        var actor=Guid.NewGuid();
        var receipts=new System.Collections.Generic.Dictionary<Guid,Guid>();
        string[] types={"Weapon","Shield","Armour"};
        for(int i=0;i<3;i++)
        {
            for(int attempt=0;attempt<2;attempt++)
                Assert.Equal(attempt>0,await JourneyManager.DeliverGear(actor,i,(owner,receipt,item)=>{
                    Assert.Equal(actor,owner);
                    Assert.Equal(types[i],item.ItemType.ToString());
                    Assert.Equal(1,item.Quantity);
                    if(receipts.TryGetValue(receipt,out var previous)) Assert.Equal(previous,item.Id);
                    receipts[receipt]=item.Id;
                    return Task.FromResult(attempt>0);
                }));
        }
        Assert.Equal(3,receipts.Count);
        Assert.False(await JourneyManager.DeliverGear(actor,3,null));
    }

    [Fact]
    public void RiverWorkshopSpendsOnceAndRequiresToolsForDust()
    {
        var state=new NextGenSoftware.OGEngine.Shared.WorldJourney();
        var site=Guid.NewGuid();
        bool Turn(string action)=>state.Apply(action.StartsWith("craft/") && action!="craft/0"?
            action+"@"+site.ToString("N")+"518524":action,state.Revision,Guid.NewGuid());
        Assert.False(Turn("craft/0"));
        Assert.False(Turn("gather/ruins"));
        Assert.True(Turn("gather/grove"));
        Assert.True(Turn("gather/mine"));
        var op=Guid.NewGuid();
        Assert.True(state.Apply("craft/0",2,op));
        Assert.True(state.Apply("craft/0",2,op));
        Assert.False(state.Apply("craft/1",2,op));
        Assert.False(Turn("craft/0"));
        Assert.True(Turn("gather/grove"));
        Assert.Equal(2,state.Workshop[0]);
        Assert.True(Turn("gather/grove"));
        Assert.False(Turn("craft/1"));
        Assert.True(Turn("2.0"));
        Assert.False(state.Apply("craft/1",state.Revision,Guid.NewGuid()));
        Assert.True(Turn("craft/1"));
        Assert.Equal(site,state.WorkshopSite);
        Assert.True(Turn("8.0"));
        state.VillageDamage[24]=150;
        Assert.False(Turn("gather/ruins"));
        Assert.True(Turn("gather/grove"));
        Assert.True(Turn("mend/24"));
        Assert.Equal(50,state.Hp(24));
        Assert.True(Turn("gather/ruins"));
        Assert.Equal(0,state.Workshop[5]);
        state.Chapter=3;
        foreach(var skill in new[]{"2.1","2.2","0.0","8.1","8.2"}) Assert.True(Turn(skill));
        for(int i=0;i<8;i++){Assert.True(Turn("gather/grove"));Assert.True(Turn("gather/mine"));}
        Assert.False(Turn("craft/3"));
        Assert.False(state.Apply("craft/2@"+Guid.NewGuid().ToString("N")+"518524",state.Revision,Guid.NewGuid()));
        Assert.False(state.Apply("craft/2@"+site.ToString("N")+"500500",state.Revision,Guid.NewGuid()));
        Assert.True(Turn("craft/2"));
        Assert.True(Turn("craft/3"));
        Assert.True(Turn("gather/ruins"));
        Assert.True(Turn("craft/4"));
        for(int i=0;i<3;i++) Assert.True(Turn("gather/ruins"));
        Assert.True(Turn("craft/5"));
        Assert.False(Turn("craft/5"));
        state=JsonConvert.DeserializeObject<NextGenSoftware.OGEngine.Shared.WorldJourney>(JsonConvert.SerializeObject(state));
        Assert.True(state.Valid());
        Assert.Equal(1,state.Workshop[11]);
        Assert.Equal(0,state.Workshop[5]);
        Assert.False(Turn("craft/9"));
        for(int i=0;i<10;i++) {Assert.True(Turn("gather/grove"));Assert.True(Turn("gather/mine"));}
        for(int i=0;i<3;i++)
        {
            Assert.False(Turn("collectGear/"+i));
            Assert.True(Turn("craft/"+(i+6)));
            Assert.True(state.WaitingGear(i));
            Assert.False(Turn("craft/"+(i+6)));
            Assert.True(Turn("collectGear/"+i));
            Assert.False(Turn("collectGear/"+i));
            Assert.False(state.WaitingGear(i));
        }
        Assert.Equal(7,state.CollectedGear);
        Assert.True(state.Valid());
    }

    [Fact]
    public void GridCannotAwardOnAnIncompleteTowerHistory()
    {
        var tower=new ParkStarTower{PlaceId="park",Level=1,ParkLatitude=1,ParkLongitude=1};
        Assert.True(HolonManager.CompleteLightHistory(tower,tower.ActivePoint()));
        Assert.Equal(0,Assert.Single(tower.LightHistory).Earned);
        tower.Level=2;
        Assert.False(HolonManager.CompleteLightHistory(tower,tower.ActivePoint()));
        tower.NoteLight(DateTime.UtcNow);
        Assert.True(HolonManager.CompleteLightHistory(tower,tower.ActivePoint()));
        tower.LightHistory.Add(null);
        Assert.False(HolonManager.CompleteLightHistory(tower,tower.ActivePoint()));
    }

    [Fact]
    public void LightPrizesSurviveOfflineSyncAndExcludeLateHelpers()
    {
        var start=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
        var a=Guid.NewGuid();var b=Guid.NewGuid();var late=Guid.NewGuid();
        var tower=new ParkStarTower{PlaceId="park",Level=9,ParkLatitude=1,ParkLongitude=1};
        tower.RewardTurn(a,10,start);
        tower.RewardTurn(b,10,start,true);
        tower.Level=10;
        tower.NoteLight(start.AddHours(1));
        tower.InstalledSurge=Guid.NewGuid();
        tower.NoteLight(start.AddHours(2));
        tower.InstalledSurge=Guid.Empty;
        tower.NoteLight(start.AddHours(3));
        Assert.Equal(0,tower.LightHistory[1].Earned);
        Assert.Equal(-50,tower.LightHistory[2].Delta);
        tower.RewardTurn(late,10,start.AddDays(1));
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        var parks=new[]{new HolonManager.LightLedger("park",tower.LightHistory.ToArray(),tower.HelpMonths),
            new HolonManager.LightLedger("rest",new ParkStarTower.LightChange[]{
                new(start,9000,9000),new(start.AddMonths(1),90000,90000)},new())};
        KarmaManager.Badge[] Awards(Guid id)=>System.Linq.Enumerable.ToArray(HolonManager.LightAwards(id,parks));
        Assert.Equal(3,Awards(a).Length);
        Assert.Equal(Awards(a),Awards(b));
        Assert.Equal("light.month.202601",Awards(a)[1].Code);
        Assert.Equal("light.earth.100000",Assert.Single(Awards(late)).Code);
        Assert.Empty(Awards(Guid.NewGuid()));
        tower.LightHistory.Clear();
        tower.PermanentLight=0;
        tower.NoteLight(DateTime.UnixEpoch,true);
        Assert.Equal(0,Assert.Single(tower.LightHistory).Earned);
        tower.Specialties["TowerRadius"]=1;
        tower.NoteLight(start);
        tower.NoteLight(start.AddHours(1));
        Assert.Equal(2,tower.LightHistory.Count);
        Assert.Equal(25,tower.LightHistory[1].Earned);
    }

    [Fact]
    public void GlobeBoundsItsResponseWithoutDroppingRegionalCounts()
    {
        var rows=new System.Collections.Generic.List<ParkStarTower.GridPoint>();
        Assert.Empty(HolonManager.GlobeMarkers(rows));
        Assert.Equal(0L,HolonManager.TowerLight(rows));
        rows.Add(new(-10,-90,7));
        for(int i=0;i<256;i++) rows.Add(new(51+i*.000001,1,i==4?10:1));
        var markers=HolonManager.GlobeMarkers(rows);
        Assert.Equal(27200L,HolonManager.TowerLight(rows));
        Assert.Equal(2,markers.Length);
        Assert.Equal(new StarlightMarker(rows[5].Latitude,1,10,256),markers[0]);
        Assert.Equal(new StarlightMarker(-10,-90,7,1),markers[1]);
        rows.Reverse();
        Assert.Equal(markers,HolonManager.GlobeMarkers(rows));
        Assert.Equal(4,Newtonsoft.Json.Linq.JObject.FromObject(markers[0]).Count);
    }

    [Fact]
    public void GridCountsOnlyDirectDistinctNeighboursAcrossDateLine()
    {
        var id=Guid.NewGuid();
        var points=new System.Collections.Generic.Dictionary<Guid,ParkStarTower.GridPoint>{
            [id]=new(0,179.999,1),[Guid.NewGuid()]=new(0,-179.999,4),
            [Guid.NewGuid()]=new(0,179.999,1),[Guid.NewGuid()]=new(0,179.99,2)};
        Assert.Equal(1,HolonManager.LinkedTowers(points,id));
        Assert.Equal(0,HolonManager.LinkedTowers(points,Guid.NewGuid()));
        for(int i=1;i<=8;i++) points.Add(Guid.NewGuid(),new(i*.0001,179.999,2));
        Assert.Equal(5,HolonManager.LinkedTowers(points,id));
    }

    [Theory]
    [InlineData("TowerSkills")]
    [InlineData("TowerPowers")]
    [InlineData("TowerSpells")]
    public void FullLeyGiftsCannotSpendAnotherCommunityPoint(string branch)
    {
        var tower=new ParkStarTower{Level=5,LeyAnchor=true};
        tower.Specialties[branch]=1;
        Assert.True(tower.CanRank(branch));
        tower.Specialties[branch]=2;
        Assert.False(tower.CanRank(branch));
        Assert.Equal(2,tower.PointsSpent);
        tower.LeyAnchor=false;
        Assert.True(tower.CanRank(branch));
        tower.Specialties[branch]=3;
        Assert.False(tower.CanRank(branch));
    }

    [Fact]
    public void SpeedBoostsOnlyTheTrainedRateAndEveryRankStillHelps()
    {
        for(int level=1;level<=10;level++)
        {
            int baseline=ParkStarTower.Rules(level).IntervalSeconds;
            Assert.Equal((double)baseline,ParkStarTower.BeamDelay(level,0,true,5));
            for(int rank=1;rank<=level;rank++)
            {
                double ordinary=ParkStarTower.BeamDelay(level,rank,false,0);
                double ley=ParkStarTower.BeamDelay(level,rank,true,0);
                double linked=ParkStarTower.BeamDelay(level,rank,true,5);
                Assert.Equal((double)baseline-rank,ordinary);
                Assert.True(linked>0 && linked<ley && ley<ordinary);
                Assert.True(linked<ParkStarTower.BeamDelay(level,rank-1,true,5));
                Assert.Equal(2.5*(1/ordinary-1d/baseline),1/linked-1d/baseline,10);
            }
        }
    }

    [Fact]
    public void MapAndParkReadExposeTheSameCappedLinkCountWithoutChangingBaseStats()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var tower=new ParkStarTower{PlaceId=visit.PlaceId,Level=3,Light=1};
        var site=CrossTimeManager.ParkProjectId(visit.PlaceId);
        var command=new CrossTimeCommand{Action="ParkTower",VisitId=visit.Id,OperationId=Guid.NewGuid(),SessionId=site};
        var board=CrossTimeManager.ParkTurn(tower,Guid.NewGuid(),command,visit,true,now,links:7).ParkTower;
        var map=CrossTimeManager.Beacon(site,tower,7).ParkTower;
        Assert.Equal(5,map.GridLinks);
        Assert.Equal(map.GridLinks,board.GridLinks);
        Assert.Equal(tower.ActiveTier().BonusPercent,map.BonusPercent);
        Assert.Equal(0,CrossTimeManager.Beacon(site,tower,-1).ParkTower.GridLinks);
        tower.Level=0;
        Assert.Equal(0,CrossTimeManager.Beacon(site,tower,4).ParkTower.GridLinks);
    }

    [Fact]
    public void GridPublishesOnlyAnActiveFixedParkCentre()
    {
        var tower=new ParkStarTower{PlaceId="park-a"};
        var visit=new PlaceVisitRecord{PlaceId="park-b",Category="Park",Latitude=50.1164,Longitude=-5.4778};
        tower.Anchor(visit);
        Assert.Null(tower.ParkLatitude);
        visit.PlaceId=tower.PlaceId;
        visit.Latitude=double.NaN;
        tower.Anchor(visit);
        Assert.Null(tower.ParkLatitude);
        visit.Latitude=50.1164;
        tower.Anchor(visit);
        Assert.Null(tower.ActivePoint());
        tower.Level=10;
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        visit.Latitude=40;
        tower.Anchor(visit);
        Assert.Equal(new ParkStarTower.GridPoint(50.1164,-5.4778,10),tower.ActivePoint());
        Assert.True(tower.LeyAnchor);
        long Score()=>HolonManager.TowerLight(new[]{tower.ActivePoint()});
        Assert.Equal(1000L,Score());
        tower.Specialties["TowerAura"]=2;
        tower.Specialties["TowerRadius"]=1;
        tower.InstalledCore=Guid.NewGuid();
        tower.InstalledSurge=Guid.NewGuid();
        Assert.Equal(1225L,Score());
        tower.InstalledSurge=Guid.Empty;
        Assert.Equal(1175L,Score());
        Assert.Equal(3,Newtonsoft.Json.Linq.JObject.FromObject(tower.ActivePoint()).Count);
        tower.Level=11;
        Assert.Null(tower.ActivePoint());
    }

    [Fact]
    public async Task FailedTowerRewardsDoNotBlockOtherHeroesOrReplayConfirmedCredits()
    {
        var tower=new ParkStarTower();
        var first=Guid.NewGuid();
        var second=Guid.NewGuid();
        var helper=new ParkStarTower.Payment(Guid.NewGuid(),10,1,false,Guid.NewGuid());
        tower.Pending[first]=helper;
        tower.Pending[second]=new(Guid.NewGuid(),100,1,true,Guid.NewGuid());
        Task<OASISResult<KarmaAkashicRecord>> Credit(Guid id,ParkStarTower.Payment p)=>
            Task.FromResult(new OASISResult<KarmaAkashicRecord>{Result=new(){
                AvatarId=p.Actor,Karma=p.Amount,KarmaSourceDesc=$"Star Tower [tower:{id:D}]" }});
        Assert.True(await KarmaManager.SettleTowerAsync(tower,(id,p)=>
            id==first ? Task.FromException<OASISResult<KarmaAkashicRecord>>(new TimeoutException()) : Credit(id,p)));
        Assert.Single(tower.Pending);
        Assert.Equal(helper,tower.Pending[first]);
        Assert.False(await KarmaManager.SettleTowerAsync(tower,(id,p)=>Credit(second,p)));
        Assert.False(await KarmaManager.SettleTowerAsync(tower,(id,p)=>Credit(id,p with {Amount=100})));
        Assert.False(await KarmaManager.SettleTowerAsync(tower,(id,p)=>Credit(id,p with {Actor=Guid.NewGuid()})));
        Assert.False(await KarmaManager.SettleTowerAsync(tower,async (id,p)=>{
            var receipt=await Credit(id,p);
            receipt.IsWarning=true;
            return receipt;
        }));
        Assert.True(await KarmaManager.SettleTowerAsync(tower,Credit));
        Assert.Empty(tower.Pending);
    }

    [Fact]
    public void OneAttackKeepsItsLeaderAndWarningUntilTheNextWave()
    {
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{PlaceId="oak",Level=4,Revision=17,Light=1};
        tower.Attract(a);
        tower.Revision++;
        int start=tower.WaveStart;
        Assert.Equal(18,start);
        var family=tower.Attack(false);
        var rift=tower.Attack(true);
        tower.Defend(b,Guid.NewGuid(),"WardPulse",Park(now),now);
        tower.Revision++;
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        Assert.Equal(family,tower.Attack(false));
        Assert.Equal(rift,tower.Attack(true));
        tower.Revision++;
        Assert.Equal(family,tower.Attack(false));
        Assert.Equal(start,tower.WaveStart);
        while(tower.Threat>0)
        {
            tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now);
            tower.Revision++;
        }
        tower.Attract(a);
        Assert.True(tower.WaveStart>start);
    }

    [Fact]
    public void TowerRifleConsumesOnceAndKeepsInterruptedCharges()
    {
        var rifle=Guid.NewGuid();
        var site=Guid.NewGuid();
        var profile=new NextGenSoftware.OASIS.API.Core.Holons.AvatarDetail();
        profile.Inventory=new System.Collections.Generic.List<NextGenSoftware.OASIS.API.Core.Interfaces.IInventoryItem>{
            new NextGenSoftware.OASIS.API.Core.Objects.InventoryItem(){Id=rifle,GameSource="One World",Name="Atlantean Pulse Rifle",Quantity=1,ItemType=NextGenSoftware.OASIS.API.Core.Enums.InventoryItemType.Weapon},
            new NextGenSoftware.OASIS.API.Core.Objects.InventoryItem(){Id=Guid.NewGuid(),GameSource="One World",Name="Pulse Cells",Quantity=2,ItemType=NextGenSoftware.OASIS.API.Core.Enums.InventoryItemType.Ammo}};
        Assert.Equal(-1,AvatarManager.PulseShots(profile,site,Guid.NewGuid(),0));
        Assert.Equal(2,AvatarManager.PulseShots(profile,site,rifle,0));
        Assert.Null(AvatarManager.PulseShots(profile,site,rifle,1));
        Assert.False(AvatarManager.ReserveCell(profile,site,Guid.NewGuid(),1));
        Assert.False(AvatarManager.ReserveCell(profile,site,rifle,2));
        Assert.True(AvatarManager.ReserveCell(profile,site,rifle,1));
        Assert.True(AvatarManager.ReserveCell(profile,site,rifle,1));
        Assert.Equal(1,profile.Inventory[1].Quantity);
        Assert.Equal(2,AvatarManager.PulseShots(profile,site,rifle,0));
        Assert.Equal(1,AvatarManager.PulseShots(profile,site,rifle,1));
        Assert.Equal(1,AvatarManager.PulseShots(profile,Guid.NewGuid(),rifle,0));
        Assert.True(AvatarManager.ReserveCell(profile,site,rifle,2));
        Assert.Single(profile.Inventory);
        Assert.True(AvatarManager.ReserveCell(profile,site,rifle,2));
        Assert.Equal(1,AvatarManager.PulseShots(profile,site,rifle,1));
        Assert.Equal(0,AvatarManager.PulseShots(profile,site,rifle,2));
        Assert.False(AvatarManager.ReserveCell(profile,site,rifle,3));
        Assert.False(AvatarManager.ReserveCell(profile,Guid.NewGuid(),rifle,1));
    }

    [Theory]
    [InlineData("Fireball","Spark","Meteor Shower")]
    [InlineData("Heal","Purify","Forest Chorus")]
    [InlineData("Stone Skin","Shrink","Crystal Castle")]
    [InlineData("Heal","Fireball","Solar Bloom")]
    [InlineData("Gust","Telekinesis","Thunder Dome")]
    [InlineData("Lantern","Regeneration","Living Fortress")]
    public void PartyCountersSurviveReloadAndRequireTwoDistinctDefenders(string first,string second,string result)
    {
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{PlaceId="oak",Threat=8,ProtectedBuilder=a};
        tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now,first);
        Assert.Equal(ParkStarTower.MagicFamily(first),tower.WaitingMagic);
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now,second);
        Assert.Null(tower.PartyHit);
        Assert.Equal(5,tower.Threat);
        tower.Defend(Guid.NewGuid(),Guid.NewGuid(),tower.Counter,Park(now),now,second);
        Assert.Equal(result,tower.PartyHit);
        Assert.Equal(result,ParkStarTower.Combine(ParkStarTower.MagicFamily(second),ParkStarTower.MagicFamily(first)));
        Assert.Null(tower.WaitingMagic);
        Assert.Equal(2,tower.Threat);
    }

    [Theory]
    [InlineData("Fire","4.1","Fireball","Storm")]
    [InlineData("Water","5.1","Purify","Life")]
    [InlineData("Air","17.1","Gust","Storm")]
    [InlineData("Earth","7.1","Stone Skin","Guard")]
    public void TowerAndArenaRequireMatchingJourneySkills(string element,string node,string spell,string family)
    {
        var side=new HarmonyArenaManager.Side{Elements=new[]{element}};
        HarmonyArenaManager.BindJourneySpells(side,new[]{node});
        Assert.Equal(spell,HarmonyArenaManager.ElementSpell(side));
        Assert.Equal(family,ParkStarTower.MagicFamily(spell));
        HarmonyArenaManager.BindJourneySpells(side,new[]{node=="4.1"?"5.1":"4.1"});
        Assert.Null(HarmonyArenaManager.ElementSpell(side));
        HarmonyArenaManager.BindJourneySpells(side,Array.Empty<string>());
        Assert.Null(HarmonyArenaManager.ElementSpell(side));
    }

    [Fact]
    public void DuetsRequireAnArenaSpellAndBoostOneCorrectCounterPerMember()
    {
        Assert.Null(CrossTimeManager.DuetSpell(new[]{"Imaginary","Resurrection"}));
        Assert.Equal("Heal",CrossTimeManager.DuetSpell(new[]{null,"Heal","Fireball"}));
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{PlaceId="oak",Threat=7,ProtectedBuilder=a};
        tower.Defend(b,Guid.NewGuid(),"WardPulse",Park(now),now,"Fireball");
        Assert.Empty(tower.DuetMembers);
        tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now,"Fireball");
        Assert.Equal(3,tower.Threat);
        tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now,"Fireball");
        Assert.Equal(2,tower.Threat);
        tower.Defend(Guid.NewGuid(),Guid.NewGuid(),tower.Counter,Park(now),now,"Fireball");
        Assert.Equal(0,tower.Threat);
        Assert.Equal(2,tower.DuetMembers.Count);
    }

    [Theory]
    [InlineData(false,10)]
    [InlineData(true,25)]
    public async Task WaveLootRewardsEveryDefenderOnceAndRetriesFailedCredits(bool boss,int gold)
    {
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{PlaceId="oak",Threat=5,ProtectedBuilder=a};
        if(boss) tower.Light=tower.BossAt;
        var friend=Guid.NewGuid();
        foreach(var player in new[]{b,b,friend})
        {
            var op=Guid.NewGuid();
            tower.Defend(player,op,"WardPulse",Park(now),now);
            tower.CreditDefender(player,op);
            if(tower.Threat>0) Assert.Empty(tower.WaveDrops);
        }
        Assert.Empty(tower.WaveDefenders);
        Assert.Equal(2,tower.WaveDrops.Count);
        string committed=JsonConvert.SerializeObject(tower);
        var ledger=new System.Collections.Generic.Dictionary<Guid,Guid>();
        Task<bool> Pay(Guid actor,Guid key,int amount)
        {
            if(amount!=gold || actor==a) return Task.FromResult(false);
            ledger.TryAdd(key,actor);
            return Task.FromResult(ledger[key]==actor);
        }
        Assert.True(await RescueGold.SettleWaveAsync(tower,(actor,key,n)=>
            actor==friend?throw new TimeoutException():Pay(actor,key,n)));
        Assert.Single(tower.WaveDrops);
        Assert.Equal(friend,System.Linq.Enumerable.Single(tower.WaveDrops.Values).Actor);
        var retry=JsonConvert.DeserializeObject<ParkStarTower>(committed);
        Assert.True(await RescueGold.SettleWaveAsync(retry,Pay));
        Assert.Empty(retry.WaveDrops);
        Assert.Equal(2,ledger.Count);
        Assert.Contains(b,ledger.Values);
        Assert.Contains(friend,ledger.Values);
        Assert.False(await RescueGold.SettleWaveAsync(retry,Pay));
    }

    [Fact]
    public void RifleHitsUseGuardVisitAndBuilderRules()
    {
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{PlaceId="oak",Threat=3,ProtectedBuilder=a};
        var op=Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(()=>tower.Defend(a,op,"WardPulse",Park(now),now));
        tower.Defend(b,op,"WardPulse",Park(now),now);
        Assert.Equal(1,tower.Threat);
        Assert.Equal(1,tower.Shots[b]);
        Assert.Throws<InvalidOperationException>(()=>tower.Defend(b,op,"WardPulse",Park(now),now));
        tower.Defend(b,Guid.NewGuid(),"WardPulse",Park(now),now);
        Assert.Equal(0,tower.Threat);
        Assert.Equal(Guid.Empty,tower.ProtectedBuilder);
    }

    [Fact]
    public void ResearchRequiresConsensusWithoutPayingKarmaOrExpandingLight()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var tower=new ParkStarTower{PlaceId="oak",Level=1};
        AlreadyHelped(tower,a,b);
        CrossTimeView Vote(Guid actor,string branch,Guid op,int rev)=>CrossTimeManager.ParkTurn(tower,actor,
            new CrossTimeCommand{Action=branch,OperationId=op,SessionId=CrossTimeManager.ParkProjectId("oak"),
                VisitId=visit.Id,Revision=rev},visit,true,now);
        var op=Guid.NewGuid();
        var first=Vote(a,"TowerPower",op,0).ParkTower;
        Assert.Equal("Chosen",first.PowerVote);
        Assert.Equal(now.AddDays(1),first.VoteEndsUtc);
        Assert.Equal(1,Vote(a,"TowerPower",op,0).Revision);
        Assert.Throws<InvalidOperationException>(()=>Vote(a,"TowerPower",Guid.NewGuid(),1));
        Assert.Throws<InvalidOperationException>(()=>Vote(b,"TowerPower",Guid.NewGuid(),0));
        Vote(b,"TowerSpeed",Guid.NewGuid(),1);
        var changed=Vote(a,"TowerSpeed",Guid.NewGuid(),2).ParkTower;
        Assert.Equal(2,changed.SpeedVotes);
        Assert.Equal(0,changed.PowerVotes);
        Assert.Equal(30,changed.IntervalSeconds);
        Assert.Equal(0,Vote(a,"TowerPower",op,0).ParkTower.PowerVotes);
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        tower.SettleVote(now.AddDays(1).AddTicks(-1));
        Assert.Equal(0,tower.SpeedRanks);
        now=now.AddDays(1);
        visit=Park(now);
        Assert.Throws<InvalidOperationException>(()=>Vote(b,"TowerPower",Guid.NewGuid(),3));
        var result=Vote(a,"ParkTower",Guid.NewGuid(),0).ParkTower;
        Assert.Equal(29,result.IntervalSeconds);
        Assert.Equal(30,result.RadiusMetres);
        Assert.Equal("Locked",result.PowerVote);
        Assert.Equal(4,tower.Revision);
        Assert.Empty(tower.Pending);
        Assert.Empty(tower.Votes);
        Assert.Null(tower.VoteEndsUtc);
    }

    [Fact]
    public void TieAndSoloPreservePointsAndFullTowersStillSpecialise()
    {
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{Level=10,SpeedRanks=9};
        void Choose(Guid who,string path)=>tower.Research(who,Guid.NewGuid(),path,tower.Revision,now);
        void Close(){now=now.AddDays(1);tower.SettleVote(now);}
        Choose(a,"TowerPower");
        Close();
        Assert.Equal(0,tower.PowerRanks);
        Choose(a,"TowerPower");Choose(b,"TowerSpeed");
        Close();
        Assert.Equal(9,tower.SpeedRanks);
        Choose(a,"TowerPower");Choose(b,"TowerPower");
        Close();
        Assert.Equal(1,tower.PowerRanks);
        Assert.Equal(3,tower.Interval);
        Assert.Throws<InvalidOperationException>(()=>Choose(a,"TowerSpeed"));
    }

    [Fact]
    public void SharedBranchesRequireRealMajoritiesAndRespectTheSharedBudget()
    {
        var tower=new ParkStarTower{PlaceId="oak",Level=7};
        var now=DateTime.UtcNow;
        void Choose(Guid actor,string key)=>tower.Research(actor,Guid.NewGuid(),key,tower.Revision,now);
        void End(){now=now.AddDays(1);tower.SettleVote(now);}
        Choose(a,"TowerStealth");Choose(b,"TowerStealth");Choose(Guid.NewGuid(),"TowerRadius");Choose(Guid.NewGuid(),"TowerPower");
        End();
        Assert.Equal(0,tower.PointsSpent);
        foreach(var branch in ParkStarTower.Branches[..7])
        {
            Choose(a,branch);Choose(b,branch);End();
            Assert.Equal(1,tower.Ranks(branch));
        }
        Assert.Equal(7,tower.PointsSpent);
        Assert.Throws<InvalidOperationException>(()=>Choose(a,"TowerPower"));
        var preview=CrossTimeManager.Beacon(CrossTimeManager.ParkProjectId("oak"),tower).ParkTower;
        Assert.Equal(100,preview.RadiusMetres);
        Assert.Equal(ParkStarTower.Rules(7).BonusPercent+5,preview.BonusPercent);
        Assert.Empty(preview.Branches);
        var gate=new CrossTimeManager.Gate{Stage="Bloom",Keeper=a,Guide=b,GuideAtRescue=true,FernRescued=true,Landmark="oak"};
        var mail=new CrossTimeManager.BeamDelivery(Guid.NewGuid(),Guid.NewGuid(),b,"Shield",60,80);
        Assert.Equal("invalid",CrossTimeManager.Land(tower,gate,mail with {East=61}));
        Assert.Equal("saved",CrossTimeManager.Land(tower,gate,mail));
    }

    [Fact]
    public void EachRescueGiftHasThreeRanksAndSharesTheTenPointBudget()
    {
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{PlaceId="oak",Level=10};
        foreach(var key in new[]{"TowerSkills","TowerPowers","TowerSpells"})
        {
            for(int rank=1;rank<=3;rank++)
            {
                tower.Research(a,Guid.NewGuid(),key,tower.Revision,now);
                tower.Research(b,Guid.NewGuid(),key,tower.Revision,now);
                now=now.AddDays(1);
                tower.SettleVote(now);
                Assert.Equal(rank,tower.Ranks(key));
            }
            Assert.Throws<InvalidOperationException>(()=>tower.Research(a,Guid.NewGuid(),key,tower.Revision,now));
        }
        Assert.Equal(9,tower.PointsSpent);
        var view=CrossTimeManager.Beacon(CrossTimeManager.ParkProjectId("oak"),tower).ParkTower;
        Assert.Equal(new TowerAuraView(0,0,0,0,3,3,3),view.Aura);
        Assert.Empty(view.Branches);
        Assert.Equal(120,view.RadiusMetres);
    }

    [Fact]
    public void AuraBonusesAreIndependentAndSharedWithoutVoterDetails()
    {
        var tower=new ParkStarTower{PlaceId="oak",Level=10};
        var now=DateTime.UtcNow;
        foreach(var key in new[]{"TowerHealth","TowerHealth","TowerMana","TowerStamina","TowerEnergy","TowerAura"})
        {
            tower.Research(a,Guid.NewGuid(),key,tower.Revision,now);
            tower.Research(b,Guid.NewGuid(),key,tower.Revision,now);
            now=now.AddDays(1);
            tower.SettleVote(now);
        }
        var preview=CrossTimeManager.Beacon(CrossTimeManager.ParkProjectId("oak"),tower).ParkTower;
        Assert.Equal(new TowerAuraView(20,10,10,10),preview.Aura);
        Assert.Equal(205,preview.BonusPercent);
        Assert.Equal(120,preview.RadiusMetres);
        Assert.Empty(preview.Branches);
    }

    [Fact]
    public void OnlyStartingGuardsTrainOnceOnACompletedConstructionWave()
    {
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{Level=4,PlaceId="oak",Light=1,VillageGuard=4,WatchExperience=20,
            RangerXp=4,HealerXp=8,HealerHp=0,Specialties=new(){["RangerJoin"]=1,["HealerJoin"]=1}};
        tower.Attract(a);
        Assert.True(tower.RangerTraining);
        Assert.False(tower.HealerTraining);
        tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now);
        Assert.True(tower.Threat>0);
        Assert.Equal(4,tower.RangerXp);
        tower=Newtonsoft.Json.JsonConvert.DeserializeObject<ParkStarTower>(Newtonsoft.Json.JsonConvert.SerializeObject(tower));
        tower.HealerHp=100;
        tower.RangerHp=0;
        void Finish()
        {
            while(tower.Threat>0) tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now);
            Assert.False(tower.RangerTraining);
            Assert.False(tower.HealerTraining);
        }
        Finish();
        Assert.Equal(5,tower.RangerXp);
        Assert.Equal(2,tower.GuardLevel("Ranger"));
        Assert.Equal(8,tower.HealerXp);
        Assert.Throws<InvalidOperationException>(()=>tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now));
        Assert.Equal(5,tower.RangerXp);
        tower.Light=tower.BossAt;
        tower.RangerHp=100;
        tower.RangerXp=44;
        tower.Attract(a);
        Finish();
        Assert.Equal(45,tower.RangerXp);
        Assert.Equal(10,tower.HealerXp);
        Assert.True(tower.CanVote("HealerWeapon"));
        tower.VillageGuard=0;
        tower.Attract(a);
        Finish();
        Assert.Equal(10,tower.HealerXp);
        tower.VillageGuard=4;
        tower.Light=1;
        tower.Specialties["TowerStealth"]=1;
        tower.CloakProgress=95;
        tower.Attract(a);
        Assert.Equal(0,tower.Threat);
        Assert.False(tower.HealerTraining);
        Assert.Equal(10,tower.HealerXp);
    }

    [Fact]
    public void EquippedWatchReinforcesConstructionWithoutReplacingPlayers()
    {
        ParkStarTower Watch()=>new ParkStarTower{Level=8,PlaceId="oak",Light=1,VillageGuard=4,
            WatchExperience=20,RangerXp=45,HealerXp=45,
            Specialties=new(){["RangerJoin"]=1,["HealerJoin"]=1,["RangerWeapon"]=1,["HealerWeapon"]=1,
                ["RangerGear"]=2,["RangerSkill"]=3,["HealerGear"]=2,["HealerSkill"]=1,["HealerSpell"]=2}};
        var live=Watch();
        live.Specialties["TowerSplit"]=1;
        live.Attract(a);
        Assert.Equal(2,live.ShieldBlocks);
        Assert.Equal(4,live.Threat);
        Assert.Equal(3,live.Flankers.Count);
        live.VillageGuard=0;
        Assert.Equal(4,live.Threat);
        var paused=Watch();
        paused.VillageGuard=0;
        paused.Attract(a);
        Assert.Equal(0,paused.ShieldBlocks);
        var resting=Watch();
        resting.RangerHp=0;
        resting.Attract(a);
        Assert.Equal(1,resting.ShieldBlocks);
        var bare=Watch();
        bare.Specialties.Remove("HealerWeapon");
        bare.Specialties.Remove("RangerWeapon");
        bare.Attract(a);
        Assert.Equal(0,bare.ShieldBlocks);
        var boss=Watch();
        boss.Light=boss.BossAt;
        boss.Attract(a);
        Assert.Equal(4,boss.ShieldBlocks);
        var capped=Watch();
        capped.Light=capped.BossAt;
        capped.Specialties["TowerShield"]=10;
        capped.LeyAnchor=true;
        capped.Attract(a);
        Assert.Equal(3,capped.Threat);
        Assert.Equal(a,capped.ProtectedBuilder);
        var small=Watch();
        small.Level=1;
        small.Attract(a);
        Assert.Equal(1,small.ShieldBlocks);
        Assert.Equal(1,small.Threat);
    }

    [Fact]
    public void CloakSkipsOrdinaryWavesShieldsBlockAndBeamsTargetSeparateFlankers()
    {
        var tower=new ParkStarTower{Level=8,PlaceId="oak",Light=1,CloakProgress=95};
        tower.Specialties["TowerStealth"]=1;
        tower.Specialties["TowerShield"]=1;
        tower.Specialties["TowerSplit"]=2;
        tower.Attract(a);
        Assert.Equal(0,tower.Threat);
        tower.Attract(a);
        Assert.Equal(1,tower.ShieldBlocks);
        Assert.Equal(5,tower.Threat);
        Assert.Equal(4,tower.Flankers.Count);
        var now=DateTime.UtcNow;
        tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now);
        Assert.Equal(2,tower.LastSplitHits);
        Assert.Equal(2,tower.Threat);
        Assert.Single(tower.Flankers);
        tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now);
        Assert.Equal(0,tower.Threat);
        tower.Light=tower.BossAt;
        tower.CloakProgress=99;
        tower.Attract(a);
        Assert.True(tower.Threat>=3);
    }

    [Fact]
    public void LinkedDefencesCarryFractionalCreditAcrossWavesAndReloads()
    {
        var tower=new ParkStarTower{Level=8,PlaceId="oak",Light=1};
        tower.Specialties["TowerShield"]=tower.Specialties["TowerSplit"]=tower.Specialties["TowerStealth"]=1;
        var a=Guid.NewGuid();
        var b=Guid.NewGuid();
        var now=DateTime.UtcNow;
        for(int wave=1;wave<=4;wave++)
        {
            tower.Attract(a,8);
            Assert.Equal(5,tower.WaveLinks);
            Assert.Equal(wave==4?2:1,tower.ShieldBlocks);
            tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
            tower.Defend(b,Guid.NewGuid(),tower.Counter,Park(now),now);
            Assert.Equal(wave==4?2:1,tower.LastSplitHits);
            tower.Threat=0;
        }
        Assert.Equal(25,tower.CloakProgress);
        Assert.Equal(0,tower.ShieldFraction+tower.SplitFraction+tower.CloakFraction);
        tower.Light=tower.BossAt;
        tower.Attract(a,5);
        Assert.Equal(25,tower.CloakProgress);
        Assert.True(tower.Threat>=3);
    }

    [Fact]
    public void CrystalSlotsAreIndependentAndOneSurgeBelongsToOnlyOneEncounter()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var tower=new ParkStarTower{PlaceId="oak",Level=1};
        AlreadyHelped(tower,a,b);
        var gate=new CrossTimeManager.Gate{Stage="Bloom",Keeper=a,Guide=b,GuideAtRescue=true,FernRescued=true,Landmark="oak"};
        var mail=new CrossTimeManager.BeamDelivery(Guid.NewGuid(),Guid.NewGuid(),b,"SurgeCrystal",18,24);
        var core=mail with {Dispatch=Guid.NewGuid(),Kind="AtlanteanCore"};
        Assert.Equal("invalid",CrossTimeManager.Land(tower,gate,mail with {East=19}));
        Assert.Equal("saved",CrossTimeManager.Land(tower,gate,mail));
        Assert.Equal("saved",CrossTimeManager.Land(tower,gate,core));
        Assert.Equal(0,tower.BeamBoost);
        ParkTowerView Turn(string action,Guid op,int revision)=>CrossTimeManager.ParkTurn(tower,a,
            new CrossTimeCommand{Action=action,OperationId=op,Revision=revision,VisitId=visit.Id,
                SessionId=CrossTimeManager.ParkProjectId("oak")},visit,true,now).ParkTower;
        var op=Guid.NewGuid();
        Assert.Equal("Active",Turn("InstallCore",op,0).CoreSocket);
        Assert.Equal("Install",Turn("InstallCore",op,0).SurgeSocket);
        Assert.Throws<InvalidOperationException>(()=>Turn("InstallSurge",op,1));
        var result=Turn("InstallSurge",Guid.NewGuid(),1);
        Assert.Equal(7,result.BeamPower);
        Assert.Equal(30,result.RadiusMetres);
        Assert.Equal("Active",result.SurgeSocket);
        Assert.Empty(tower.Pending);
        Assert.Equal("invalid",CrossTimeManager.Land(tower,gate,mail with {Dispatch=Guid.NewGuid()}));
        var encounter=Guid.NewGuid();
        Assert.True(tower.BindSurge(mail.Dispatch,encounter,out var change));
        Assert.True(change);
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        Assert.True(tower.BindSurge(mail.Dispatch,encounter,out change));
        Assert.False(change);
        Assert.False(tower.BindSurge(mail.Dispatch,Guid.NewGuid(),out _));
        Assert.Equal("duplicate",CrossTimeManager.Land(tower,gate,mail));
        Assert.Equal("Empty",Turn("ParkTower",Guid.NewGuid(),0).SurgeSocket);
        Assert.Equal(2,tower.BeamBoost);
        Assert.Equal("saved",CrossTimeManager.Land(tower,gate,mail with {Dispatch=Guid.NewGuid()}));
        Assert.Equal("Install",Turn("ParkTower",Guid.NewGuid(),0).SurgeSocket);
    }

    [Fact]
    public void TwoAmmoDropsStackAndLostRepliesDoNotRefillTheStack()
    {
        var avatar=new NextGenSoftware.OASIS.API.Core.Holons.AvatarDetail();
        var first=Guid.NewGuid();
        var second=Guid.NewGuid();
        int Add(Guid dispatch,bool write)
        {
            var grant=AvatarManager.ApplyInventoryAddition(avatar,CrossTimeManager.CargoItem(dispatch,"Ammo"),
                dispatch,out var changed);
            Assert.Equal(write,changed);
            Assert.False(grant.IsError);
            return grant.Result.Quantity;
        }
        Assert.Equal(12,Add(first,true));
        Assert.Equal(12,Add(first,false));
        Assert.Equal(24,Add(second,true));
        Assert.Single(avatar.Inventory);
        avatar.Inventory[0].Quantity=7;
        Assert.Equal(7,Add(second,false));
        Assert.Equal(7,Add(first,false));
    }

    [Fact]
    public async System.Threading.Tasks.Task GearIsPrivateRepeatableAndRetrySafe()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var tower=new ParkStarTower{PlaceId="oak",Level=1};
        var gate=new CrossTimeManager.Gate{Stage="Bloom",Keeper=a,Guide=b,GuideAtRescue=true,FernRescued=true,Landmark="oak"};
        var mail=new CrossTimeManager.BeamDelivery(Guid.NewGuid(),Guid.NewGuid(),b,"Ammo",18,24);
        var board=new CrossTimeCommand{Action="ParkTower",OperationId=Guid.NewGuid(),VisitId=visit.Id};
        ParkTowerView Read(Guid actor)=>CrossTimeManager.ParkTurn(tower,actor,board,visit,true,now).ParkTower;
        Assert.Equal("invalid",CrossTimeManager.Land(tower,gate,mail with {East=19}));
        Assert.Equal("saved",CrossTimeManager.Land(tower,gate,mail));
        Assert.Empty(tower.Support);
        Assert.Null(Read(b).PickupToken);
        Assert.Null(CrossTimeManager.Beacon(CrossTimeManager.ParkProjectId("oak"),tower).ParkTower.PickupToken);
        Assert.Equal("Ammo",Read(a).PickupKind);
        var cmd=new CrossTimeCommand{Action="CollectParcel",SessionId=CrossTimeManager.ParkProjectId("oak"),
            OperationId=Read(a).PickupToken.Value,VisitId=visit.Id};
        Guid creditId=Guid.Empty;
        System.Threading.Tasks.Task<(bool Claimed,Guid Receipt)> Take(Guid who,bool ok)=>CrossTimeManager.CollectParcel(tower,who,cmd,(op,item)=>{
            Assert.Equal(12,item.Quantity);
            Assert.Equal("Pulse Cells",item.Name);
            if(creditId!=Guid.Empty) Assert.Equal(creditId,op);
            creditId=op;
            return System.Threading.Tasks.Task.FromResult(ok);
        });
        await Assert.ThrowsAsync<InvalidOperationException>(()=>Take(b,true));
        Assert.Equal(Guid.Empty,creditId);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>Take(a,false));
        Assert.Equal(cmd.OperationId,Read(a).PickupToken.Value);
        ParkTowerView Recover(Guid actor)=>CrossTimeManager.ParkTurn(tower,actor,new CrossTimeCommand{
            SessionId=cmd.SessionId,OperationId=cmd.OperationId,VisitId=visit.Id,Action="ParkTower"},visit,true,now).ParkTower;
        Assert.Null(Recover(a).PickupReceipt);
        var first=await Take(a,true);
        var revision=tower.Revision;
        Assert.Equal(first.Receipt,Recover(a).PickupReceipt);
        Assert.Null(Recover(b).PickupReceipt);
        Assert.Equal(revision,tower.Revision);
        Assert.True(first.Claimed);
        Assert.Equal(creditId,first.Receipt);
        Assert.NotEqual(Guid.Empty,first.Receipt);
        Assert.NotEqual(cmd.OperationId,first.Receipt);
        Assert.Null(Read(a).PickupReceipt);
        Assert.Null(Read(b).PickupReceipt);
        Assert.Null(CrossTimeManager.Beacon(CrossTimeManager.ParkProjectId("oak"),tower).ParkTower.PickupReceipt);
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        var replay=await Take(a,false);
        Assert.False(replay.Claimed);
        Assert.Equal(first.Receipt,replay.Receipt);
        Assert.Null(Read(a).PickupToken);
        Assert.Equal("duplicate",CrossTimeManager.Land(tower,gate,mail));
        Assert.Equal("saved",CrossTimeManager.Land(tower,gate,mail with {Dispatch=Guid.NewGuid()}));
        Assert.NotEqual(cmd.OperationId,Read(a).PickupToken.Value);
        Assert.Equal(0,tower.BeamBoost);
        Assert.Equal(0,tower.GuardPower);
    }

    [Fact]
    public void BeamLandingsUseOnlyActivatedLightAndNeverStackOrInterrupt()
    {
        var gate=new CrossTimeManager.Gate{Stage="Bloom",Keeper=a,Guide=b,GuideAtRescue=true,FernRescued=true,Landmark="oak"};
        var mail=new CrossTimeManager.BeamDelivery(Guid.NewGuid(),Guid.NewGuid(),b,"Dino",18,24);
        var tower=new ParkStarTower{PlaceId="oak"};
        string Land(CrossTimeManager.BeamDelivery item)=>CrossTimeManager.Land(tower,gate,item);
        Assert.Equal("invalid",Land(mail));
        tower.Level=1;
        tower.Light=8;
        Assert.Equal("invalid",Land(mail with {East=19}));
        Assert.Equal("invalid",Land(mail with {East=int.MinValue}));
        Assert.Equal("invalid",Land(mail with {Guide=a}));
        Assert.Equal("invalid",Land(mail with {Kind="Anything"}));
        Assert.Equal("saved",Land(mail));
        Assert.Equal("duplicate",Land(mail));
        Assert.Equal("invalid",Land(mail with {Dispatch=Guid.NewGuid()}));
        Assert.Equal(1,tower.GuardPower);
        tower.Attract(a);
        int hits=tower.Threat;
        var unsupported=new ParkStarTower{Level=1,Light=8};
        unsupported.Attract(a);
        Assert.Equal(unsupported.Threat-1,hits);
        tower.Level=2;
        Assert.Equal("saved",Land(mail with {Kind="Shield",East=19,Dispatch=Guid.NewGuid()}));
        Assert.Equal(hits,tower.Threat);
        foreach(string kind in new[]{"Weapon","Ammo","PowerUp","Guide","Armor","Supplies"})
            Assert.Equal("saved",Land(mail with {Kind=kind,Dispatch=Guid.NewGuid()}));
        Assert.Equal(1,tower.GuardPower);
        Assert.Equal(2,tower.BeamBoost);
        Assert.Equal(0,tower.Revision);
    }

    [Fact]
    public void RaidGuardsEarnOnceAcrossReconnectWithoutPayingForAnOldUpgrade()
    {
        var site=CrossTimeManager.ParkProjectId("oak");
        const int wave=1479001;
        long minute=wave*720L+NextGenSoftware.OGEngine.Shared.WorldJourney.RaidRoll(site,wave,3)%720;
        var now=new DateTime(minute*TimeSpan.TicksPerMinute,DateTimeKind.Utc).AddSeconds(-30);
        var visit=Park(now);
        var tower=new ParkStarTower{PlaceId="oak",Level=10,RaidWindow=wave-1};
        var command=new CrossTimeCommand{Action="GuardRaid",VisitId=visit.Id,OperationId=Guid.NewGuid(),SessionId=site};
        CrossTimeManager.ParkTurn(tower,a,command,visit,true,now);
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        var replay=CrossTimeManager.ParkTurn(tower,a,command,visit,true,now.AddSeconds(1));
        Assert.True(replay.ParkTower.GuardingRaid);
        var read=new CrossTimeCommand{Action="ParkTower",VisitId=visit.Id,OperationId=Guid.NewGuid(),SessionId=site};
        var mine=CrossTimeManager.ParkTurn(tower,a,read,visit,true,now.AddSeconds(2)).ParkTower;
        var other=CrossTimeManager.ParkTurn(tower,b,read,visit,true,now.AddSeconds(2)).ParkTower;
        Assert.True(mine.GuardingRaid);
        Assert.False(mine.CanGuardRaid);
        Assert.Equal(mine.RaidGuards,other.RaidGuards);
        Assert.False(other.GuardingRaid);
        Assert.True(other.CanGuardRaid);
        Assert.False(CrossTimeManager.Beacon(site,tower).ParkTower.GuardingRaid);
        Assert.False(CrossTimeManager.ParkTurn(tower,a,read,visit,true,now.AddSeconds(30)).ParkTower.GuardingRaid);
        var reward=Assert.Single(tower.Pending).Value;
        Assert.Equal(10,reward.Amount);
        Assert.Equal(10,reward.Tier);
        Assert.False(reward.Completion);
        Assert.Equal(a,reward.Actor);
        Assert.Empty(tower.Contributors);
        Assert.Contains("You  •  Defender  •  1 min",CrossTimeManager.HeroPage(site,tower,a,0).Signal);
        Assert.Contains(ParkStarTower.Month(now),tower.HelpMonths[tower.Alias(a)].Keys);
        tower.Revision++;
        tower.RewardTurn(a,10,now.AddSeconds(20),true,true);
        Assert.Single(tower.Pending);
        tower.Revision++;
        tower.RewardTurn(a,10,now.AddMinutes(1),true,true);
        Assert.Equal(2,tower.Pending.Count);
    }

    [Fact]
    public void EveryHelperEarnsOncePerActiveMinuteAndSharesCompletion()
    {
        var now=DateTime.UtcNow;
        var tower=new ParkStarTower{PlaceId="oak",Light=1,Revision=1};
        tower.RewardTurn(a,1,now);
        tower.Revision++;
        tower.RewardTurn(a,1,now.AddSeconds(59));
        Assert.Equal(10,Assert.Single(tower.Pending).Value.Amount);
        tower.Revision++;
        tower.RewardTurn(b,1,now,true);
        var heroes=CrossTimeManager.HeroPage(CrossTimeManager.ParkProjectId("oak"),tower,b,0);
        Assert.Contains("You  •  Defender",heroes.Signal);
        Assert.Contains("Hero 1  •  Builder",heroes.Signal);
        Assert.DoesNotContain(a.ToString(),heroes.Signal);
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        var preview=CrossTimeManager.Beacon(CrossTimeManager.ParkProjectId("oak"),tower);
        Assert.Equal(1,preview.ParkTower.Light);
        Assert.Equal(0,preview.ParkTower.TowerMaxHp);
        var damaged=new ParkStarTower {PlaceId="oak",Level=1,TowerDamage=125};
        var marker=CrossTimeManager.Beacon(CrossTimeManager.ParkProjectId("oak"),damaged);
        Assert.Equal(375,marker.ParkTower.TowerHp);
        Assert.Equal(500,marker.ParkTower.TowerMaxHp);
        Assert.Empty(marker.Actions);
        Assert.False(marker.ParkTower.CanMend);
        Assert.False(marker.ParkTower.CanGuardRaid);
        damaged.TowerDamage=500;
        Assert.Equal(0,CrossTimeManager.Beacon(CrossTimeManager.ParkProjectId("oak"),damaged).ParkTower.TowerHp);
        Assert.Empty(preview.Actions);
        Assert.DoesNotContain(a.ToString(),JsonConvert.SerializeObject(preview));
        tower.Level=1;
        tower.Revision++;
        tower.RewardTurn(a,1,now.AddMinutes(1));
        Assert.Empty(tower.Contributors);
        Assert.Equal(5,tower.Pending.Count);
        Assert.Equal(100,tower.Pending.Values.Single(p=>p.Actor==a && p.Completion).Amount);
        Assert.Equal(100,tower.Pending.Values.Single(p=>p.Actor==b && p.Completion).Amount);
        for(int i=0;i<5;i++)
        {
            tower.Revision++;
            tower.RewardTurn(Guid.NewGuid(),2,now);
        }
        var first=CrossTimeManager.HeroPage(CrossTimeManager.ParkProjectId("oak"),tower,a,0);
        Assert.Equal("Next",Assert.Single(first.Actions));
        Assert.StartsWith("You",first.Signal);
        var last=CrossTimeManager.HeroPage(CrossTimeManager.ParkProjectId("oak"),tower,a,1);
        Assert.Empty(last.Actions);
        Assert.DoesNotContain("You",last.Signal);
        Assert.True(last.Joined);
        Assert.Equal("#1  "+first.Signal.Split('\n')[0],last.Role);
        Assert.Equal(first.Role,last.Role);
        var visitor=CrossTimeManager.HeroPage(CrossTimeManager.ParkProjectId("oak"),tower,Guid.NewGuid(),0);
        Assert.False(visitor.Joined);
        Assert.Null(visitor.Role);
        Assert.DoesNotContain("You",visitor.Signal);
        Assert.Equal(2,last.Signal.Split('\n').Length);
        Assert.Equal(500,ParkStarTower.FinishKarma(10));
        var history=Enumerable.Range(0,100).Select(i=>new KarmaTransaction{Id=Guid.NewGuid(),RelatedEntityId=Guid.NewGuid(),
            Amount=100,SourceType=NextGenSoftware.OASIS.API.Core.Enums.KarmaSourceType.Game,PositiveActivity="BeATeamPlayer",
            Description="Star Tower 1 completed"}).ToList();
        int Count(int n)=>KarmaManager.FieldBadges(history.Take(n).Concat(history.Take(1)),null,0)
            .Count(x=>x.Code.StartsWith("field.tower."));
        Assert.Equal(3,Count(19));
        Assert.Equal(4,Count(20));
        Assert.Equal(6,Count(100));
    }

    [Fact]
    public void StarBonusAddsTenToTwoHundredPercent()
    {
        int[] capacity={110,131,152,173,194,216,237,258,279,300};
        for(int level=1;level<=10;level++)
            Assert.Equal(capacity[level-1],100+ParkStarTower.Rules(level).BonusPercent);
    }

    [Fact]
    public void LateHelpersShortenFullMeterUntilActivation()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var tower=new ParkStarTower{PlaceId="oak",Light=4,BeganUtc=now.AddHours(-25)};
        tower.LastChannel[a]=tower.LastChannel[b]=now.AddDays(-1);
        var c=Guid.NewGuid();
        var d=Guid.NewGuid();
        AlreadyHelped(tower,a,b,c,d);
        var cmd=new CrossTimeCommand{Action="ParkTower",OperationId=Guid.NewGuid(),VisitId=visit.Id};
        var read=CrossTimeManager.ParkTurn(tower,c,cmd,visit,true,now);
        Assert.Equal("ChannelLight",Assert.Single(read.Actions));
        Assert.False(tower.Channel(a,Guid.NewGuid(),visit,now));
        cmd.SessionId=read.SessionId;
        cmd.Action="ChannelLight";
        CrossTimeManager.ParkTurn(tower,c,cmd,visit,true,now);
        Assert.Equal(0,tower.Threat);
        Assert.Equal(now.AddHours(7),tower.UnlockAt);
        Assert.True(tower.Channel(d,Guid.NewGuid(),visit,now));
        Assert.True(tower.Ready(now));
        Assert.Equal(4,tower.Light);
        Assert.False(tower.Channel(Guid.NewGuid(),Guid.NewGuid(),visit,now));
    }

    [Fact]
    public void StarBeamSharesOneClockAndCannotFinishWithoutEveryFriend()
    {
        var now=DateTime.UtcNow;
        var one=Park(now);
        var two=Park(now);
        var site=HarmonyArenaManager.SharedAnchor(new[]{one,two},now);
        Assert.NotEqual(Guid.Empty,site);
        two.PlaceId="other";
        Assert.Equal(Guid.Empty,HarmonyArenaManager.SharedAnchor(new[]{one,two},now));
        Assert.Equal(Guid.Empty,HarmonyArenaManager.SharedAnchor(new[]{one,one},now.AddMinutes(2)));
        var match=new HarmonyArenaManager.Match{Mode="Restore",Begun=true,Until=now.AddMinutes(10),
            BeamSite=site,BeamLevel=1,NextBeamUtc=now.AddSeconds(30)};
        match.Players.Add(new(){Owner=a,Elements=new[]{"Fire"}});
        match.Players.Add(new(){Owner=b,Elements=new[]{"Water"}});
        match.LightCasters.Add(a);
        Assert.Equal(0,HarmonyArenaManager.StarBeam(match,now.AddSeconds(29),100));
        Assert.Equal(5,HarmonyArenaManager.StarBeam(match,now.AddSeconds(30),100));
        match=JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(JsonConvert.SerializeObject(match));
        Assert.Equal(0,HarmonyArenaManager.StarBeam(match,now.AddSeconds(30),100));
        Assert.Equal(2,HarmonyArenaManager.StarBeam(match,now.AddMinutes(3),3));
        Assert.Equal(0,HarmonyArenaManager.StarBeam(match,now.AddMinutes(3),3));
        match.LightCasters.Add(b);
        match.BeamBoost=4;
        Assert.Equal(9,HarmonyArenaManager.StarBeam(match,now.AddSeconds(210),100));
        match.SurgeActive=true;
        match=JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(JsonConvert.SerializeObject(match));
        Assert.Equal(13,HarmonyArenaManager.StarBeam(match,now.AddMinutes(4),100));
        match.LeyBeam=true;
        match=JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(JsonConvert.SerializeObject(match));
        Assert.Equal(26,HarmonyArenaManager.StarBeam(match,now.AddMinutes(5),100));
        match.BeamLinks=5;
        match.BeamSpeed=1;
        Assert.Equal(32,HarmonyArenaManager.StarBeam(match,now.AddMinutes(6),100));
        Assert.Equal(now.AddMinutes(6).AddSeconds(ParkStarTower.BeamDelay(1,1,true,5)),match.NextBeamUtc);
        Assert.Equal(0,HarmonyArenaManager.StarBeam(match,now.AddMinutes(6).AddSeconds(27),100));
        match=JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(JsonConvert.SerializeObject(match));
        Assert.Equal(33,HarmonyArenaManager.StarBeam(match,now.AddMinutes(7),100));
        match.BeamSpeed=0;
        match.BeamLinks=0;
        match.LeyBeam=false;
        match.NextBeamUtc=now.AddMinutes(4);
        match.BeamLevel=10;
        Assert.Equal(3,HarmonyArenaManager.StarBeam(match,now.AddMinutes(4),3));
        Assert.Equal(now.AddMinutes(4).AddSeconds(12),match.NextBeamUtc);
        match.Target=3;
        HarmonyArenaManager.Move(match,0,"Heal",now.AddMinutes(5));
        Assert.True(match.Finished);
        Assert.Equal(0,match.Target);
        Assert.Contains("Star Beam cleared 3",match.Message);
        match.Finished=false;
        match.Mode="Duel";
        Assert.Equal(0,HarmonyArenaManager.StarBeam(match,now.AddMinutes(6),100));
    }

    [Fact]
    public void FinalLightTriggersFirstBossEvenWhenTheClockHasExpired()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var tower=new ParkStarTower{PlaceId="oak",Light=3,BeganUtc=now.AddDays(-2)};
        tower.LastChannel[a]=tower.LastChannel[b]=now.AddDays(-1);
        AlreadyHelped(tower,a,b);
        var cmd=new CrossTimeCommand{Action="ChannelLight",OperationId=Guid.NewGuid(),
            SessionId=CrossTimeManager.ParkProjectId("oak"),VisitId=visit.Id};
        var response=CrossTimeManager.ParkTurn(tower,a,cmd,visit,true,now);
        Assert.StartsWith("Hold:Thorn:",response.Signal);
        Assert.Empty(response.Actions);
        cmd.Action="ParkTower";
        var guard=CrossTimeManager.ParkTurn(tower,b,cmd,visit,true,now);
        Assert.StartsWith("Guard:Thorn:",guard.Signal);
        Assert.Contains(tower.Counter,guard.Actions);
    }

    [Fact]
    public void BiggerTeamsSpeedConstructionAndEveryTierHasADistinctBoss()
    {
        var names=new System.Collections.Generic.HashSet<string>();
        int previous=0;
        for(int level=0;level<10;level++)
        {
            var now=DateTime.UtcNow;
            var tower=new ParkStarTower{Level=level,BeganUtc=now};
            tower.LastChannel[a]=tower.LastChannel[b]=now;
            var normal=tower.UnlockAt;
            tower.LastChannel[Guid.NewGuid()]=now;
            Assert.True(tower.UnlockAt<normal);
            int total=ParkStarTower.Rules(level+1).LightNeeded;
            Assert.InRange((double)tower.BossAt/total,0.90,1.0);
            Assert.InRange(Math.Abs(tower.BossAt-total*0.95),0,0.5);
            tower.Light=tower.BossAt;
            tower.Attract(a);
            Assert.True(names.Add(tower.Attack(false)));
            Assert.True(tower.Threat>previous);
            previous=tower.Threat;
        }
    }

    static void AlreadyHelped(ParkStarTower tower,params Guid[] actors)
    {
        foreach(var actor in actors)
        {
            var key=CrossTimeManager.ParkProjectId(CrossTimeManager.ParkProjectId(tower.PlaceId).ToString("N")+":"+actor.ToString("N"));
            tower.OakSteps[key]=new(){Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid()};
        }
    }

    [Fact]
    public void OakRequestsStayWithOneVisitorAndOnePark()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var project=new ParkStarTower{PlaceId=visit.PlaceId};
        var cmd=new CrossTimeCommand{Action="ParkTower",OperationId=Guid.NewGuid(),VisitId=visit.Id};
        CrossTimeView Turn(Guid actor)=>CrossTimeManager.ParkTurn(project,actor,cmd,visit,true,now);
        var view=Turn(a);
        cmd.SessionId=view.SessionId;
        cmd.Action="ChannelLight";
        Assert.Throws<InvalidOperationException>(()=>Turn(a));
        foreach(string task in new[]{"OakAcorn","OakTidy","OakHug"})
        {
            Assert.Equal(task,Assert.Single(view.Actions));
            cmd.Action=task;
            cmd.Revision=view.Revision;
            cmd.OperationId=Guid.NewGuid();
            view=Turn(a);
            Assert.Equal(cmd.Revision+1,Turn(a).Revision);
            project=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(project));
        }
        Assert.Equal("ChannelLight",Assert.Single(view.Actions));
        cmd.Action="ParkTower";
        Assert.Equal("OakAcorn",Turn(b).Signal);
    }

    [Fact]
    public void AncientCrystalNeedsRecoveredPartnerCapsuleAndCannotBePlacedTwice()
    {
        var now=DateTime.UtcNow;
        var visit=Park(now);
        var tower=new ParkStarTower{PlaceId="oak",Level=7,Light=32,Local=3,BeganUtc=now.AddDays(-17)};
        AlreadyHelped(tower,a,b);
        tower.LastChannel[a]=tower.LastChannel[b]=now.AddDays(-1);
        var gate=new CrossTimeManager.Gate{Stage="Buried",Keeper=a,Guide=b,GuideAtRescue=true,FernRescued=true,Landmark="oak"};
        var mail=new CrossTimeManager.CrystalDelivery(Guid.NewGuid(),b);
        Assert.Equal("pending",CrossTimeManager.Deliver(tower,gate,mail));
        gate.Stage="Bloom";
        gate.Sanctuary=true;
        Assert.Equal("invalid",CrossTimeManager.Deliver(tower,gate,mail));
        gate.Sanctuary=false;
        Assert.Equal("invalid",CrossTimeManager.Deliver(tower,gate,mail with {Guide=a}));
        gate.Landmark="elsewhere";
        Assert.Equal("invalid",CrossTimeManager.Deliver(tower,gate,mail));
        gate.Landmark="oak";
        var cmd=new CrossTimeCommand{SessionId=CrossTimeManager.ParkProjectId("oak"),Action="PlaceAncient",
            OperationId=Guid.NewGuid(),VisitId=visit.Id};
        CrossTimeView Place(Guid actor)=>CrossTimeManager.ParkTurn(tower,actor,cmd,visit,true,now);
        Assert.Throws<InvalidOperationException>(()=>Place(a));
        Assert.Equal("saved",CrossTimeManager.Deliver(tower,gate,mail));
        cmd.Revision=1;
        Assert.Equal(8,Place(a).ParkTower.Level);
        tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
        Assert.Equal("duplicate",CrossTimeManager.Deliver(tower,gate,mail));
        Assert.Equal(2,Place(a).Revision);
        Assert.Throws<InvalidOperationException>(()=>Place(b));
        Assert.Single(tower.Placements);
    }

    [Fact]
    public async System.Threading.Tasks.Task CrystalHostRetriesUntilBloomAndRejectsExtraFields()
    {
        var id=Guid.NewGuid();
        var file=System.IO.Path.Combine(System.IO.Path.GetTempPath(),id+".crystal");
        var mail=new CrossTimeManager.CrystalDelivery(id,b);
        try
        {
            System.IO.File.WriteAllText(file,JsonConvert.SerializeObject(mail));
            Assert.Equal("pending",await RankedRoundWorker.ImportCrystal(file,x=>System.Threading.Tasks.Task.FromResult("pending")));
            Assert.True(System.IO.File.Exists(file));
            Assert.Equal("saved",await RankedRoundWorker.ImportCrystal(file,x=>{
                Assert.Equal(mail,x);
                return System.Threading.Tasks.Task.FromResult("saved");
            }));
            Assert.True(System.IO.File.Exists(file+".saved"));
            System.IO.File.WriteAllText(file,JsonConvert.SerializeObject(new{mail.GateId,mail.Guide,Quantity=10}));
            Assert.Equal("invalid",await RankedRoundWorker.ImportCrystal(file,x=>throw new InvalidOperationException()));
        }
        finally
        {
            foreach(string suffix in new[]{"",".saved",".invalid"}) System.IO.File.Delete(file+suffix);
        }
    }

    readonly Guid a=Guid.NewGuid(), b=Guid.NewGuid();
    static PlaceVisitRecord Park(DateTime now)=>new(){Id=Guid.NewGuid(),PlaceId="oak",Category="Park",VisitedUtc=now};
    [Fact]
    public void EveryUpgradeRequiresTimeFriendsAndTheRightCrystals()
    {
        var tower=new ParkStarTower{PlaceId="oak"};
        var now=new DateTime(2027,1,1,12,0,0,DateTimeKind.Utc);
        Assert.False(tower.CanBuild(0));
        Assert.True(ParkStarTower.OnLeyLine(50.1164,-5.4778));
        Assert.False(ParkStarTower.OnLeyLine(double.NaN,0));
        Assert.False(ParkStarTower.OnLeyLine(52.25,.72));
        var ley=new ParkStarTower{Level=1,LeyAnchor=true};
        var wide=new ParkStarTower{Level=10,LeyAnchor=true};
        wide.Specialties["TowerRadius"]=10;
        Assert.True(wide.CanBuild(490,5));
        Assert.False(wide.CoversLanding(490.01,9));
        Assert.False(wide.CanBuild(441,0));
        Assert.Equal(60,ley.Reach(5));
        Assert.True(ley.CoversLanding(60));
        Assert.False(ley.CoversLanding(60.01));
        ley.LeyAnchor=null;
        Assert.False(ley.CoversLanding(31));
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
        var third=Guid.NewGuid();
        AlreadyHelped(project,a,b,third);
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
        Assert.Throws<InvalidOperationException>(()=>Turn(b));
        Assert.StartsWith("Hold:",first.Signal);
        for(int i=0;i<2;i++)
        {
            cmd.Action=project.Counter;
            cmd.OperationId=Guid.NewGuid();
            Assert.Throws<InvalidOperationException>(()=>Turn(a));
            Assert.Throws<InvalidOperationException>(()=>Turn(b,false));
            var helper=i==0?b:third;
            var response=Turn(helper);
            Assert.Equal(response.Revision,Turn(helper).Revision);
            Assert.Throws<InvalidOperationException>(()=>Turn(Guid.NewGuid()));
            cmd.Revision=response.Revision;
            project=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(project));
        }
        cmd.OperationId=Guid.NewGuid();
        cmd.Action="ChannelLight";
        var second=Turn(b);
        Assert.Equal(2,second.ParkTower.Light);
        Assert.Equal(2,second.ParkTower.Helpers);
        Assert.Equal(4,second.Revision);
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
    public void CrystalHuntSurvivesPartnerChangesAndNeverSpendsAnAncientCrystal()
    {
        foreach(int level in new[]{0,3,7,9})
        {
            var now=DateTime.UtcNow;
            var tier=ParkStarTower.Rules(level+1);
            var tower=new ParkStarTower{PlaceId="oak",Level=level,Light=tier.LightNeeded,BeganUtc=now.AddDays(-tier.Days)};
            AlreadyHelped(tower,a,b);
            tower.LastChannel[a]=tower.LastChannel[b]=now.AddDays(-1);
            var park=Park(now);
            var cmd=new CrossTimeCommand{Action="ParkTower",OperationId=Guid.NewGuid(),VisitId=park.Id};
            CrossTimeView Turn(Guid actor)=>CrossTimeManager.ParkTurn(tower,actor,cmd,park,true,now);
            var current=Turn(a);
            cmd.SessionId=current.SessionId;
            for(int i=1;i<=3;i++)
            {
                Assert.EndsWith(i.ToString(),current.Signal);
                string correct="Crystal"+current.Signal[..^1];
                cmd.Action=Array.Find(current.Actions,x=>x!=correct);
                cmd.OperationId=Guid.NewGuid();
                cmd.Revision=current.Revision;
                Assert.Throws<InvalidOperationException>(()=>Turn(a));
                cmd.Action=correct;
                var actor=i==2?b:a;
                current=Turn(actor);
                Assert.Equal(current.Revision,Turn(actor).Revision);
                Assert.Throws<InvalidOperationException>(()=>Turn(actor==a?b:a));
                tower=JsonConvert.DeserializeObject<ParkStarTower>(JsonConvert.SerializeObject(tower));
                if(i==2)
                {
                    Assert.StartsWith("Hold:",current.Signal);
                    cmd.Action="ParkTower";
                    var guard=Turn(a);
                    Assert.StartsWith("Guard:",guard.Signal);
                    Assert.DoesNotContain("ODOOM",guard.Signal);
                    Assert.DoesNotContain("OQUAKE",guard.Signal);
                    cmd.OperationId=Guid.NewGuid();
                    cmd.Action="CrystalSun";
                    cmd.Revision=current.Revision;
                    Assert.Throws<InvalidOperationException>(()=>Turn(a));
                    while(tower.Threat>0)
                    {
                        cmd.OperationId=Guid.NewGuid();
                        cmd.Revision=current.Revision;
                        cmd.Action=tower.Counter;
                        current=Turn(a);
                    }
                    Assert.EndsWith("3",current.Signal);
                }
            }
            Assert.Single(tower.Crystals);
            Assert.Equal(0,tower.CrystalStep);
            Assert.Equal(level==0?1:level,tower.Level);
            Assert.Equal(tier.AtlanteanCrystals,level==0?0:current.ParkTower.AtlanteanNeeded);
            if(level>0)
            {
                Assert.Empty(current.Actions);
                cmd.Action="ParkTower";
                Assert.Equal(3,Turn(b).Actions.Length);
            }
        }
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

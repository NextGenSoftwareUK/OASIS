using System;
using Xunit;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Managers;
using Arena=NextGenSoftware.OASIS.API.Core.Managers.HarmonyArenaManager;

public class ArenaResistanceTests
{
    [Fact]
    public void SoloGuardianHostCanWinAndClaimAfterReload()
    {
        var now=DateTime.UtcNow;
        var owner=Guid.NewGuid();
        var m=new Arena.Match {Mode="Rescue",Until=now.AddMinutes(5)};
        m.Players.Add(new Arena.Side {Owner=owner,Pets=new[]{Guid.NewGuid()},Elements=new[]{"Water"},Levels=new[]{1}});
        Assert.Contains("Begin",Arena.Choices(m,0,now));
        Assert.DoesNotContain("Light Boss",Arena.Choices(m,0,now));
        Arena.Move(m,0,"Begin",now);
        for(int turn=0;turn<20 && !m.Finished;turn++)
        {
            Assert.Contains("Pulse",Arena.Choices(m,0,now));
            Arena.Move(m,0,"Pulse",now);
        }
        Assert.True(m.Finished);
        m.CompletedUtc=now;
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<Arena.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.Contains("Celebrate",Arena.Choices(m,0,now));
        var drop=RescueGold.ForVictory(owner,Guid.NewGuid(),m.Mode,m.Finished,m.Abandoned,m.Energy,m.Target,new[]{owner},false);
        Assert.Equal(10,drop.coins);
        m.Celebrated.Add(owner);
        Assert.DoesNotContain("Celebrate",Arena.Choices(m,0,now));
    }

    [Theory]
    [InlineData("Ether","Ice","Aurora")]
    [InlineData("Nature","Crystal","Grove")]
    [InlineData("Rainbow","Light","Prism")]
    public void RescuePairSurvivesReloadWithAStableReceiptForEachPlayer(string a,string b,string combo)
    {
        var now=DateTime.UtcNow;
        var id=Guid.NewGuid();
        var owners=new[]{Guid.NewGuid(),Guid.NewGuid()};
        Arena.Match Reload(Arena.Match match)=>Newtonsoft.Json.JsonConvert.DeserializeObject<Arena.Match>(
            Newtonsoft.Json.JsonConvert.SerializeObject(match));
        var m=new Arena.Match {Mode="Rescue",Begun=true,Until=now.AddMinutes(5),Target=46};
        for(int i=0;i<2;i++) m.Players.Add(new Arena.Side {
            Owner=owners[i],Pets=new[]{Guid.NewGuid()},Elements=new[]{i==0?a:b},Levels=new[]{1}});
        Assert.Equal(combo,Arena.NextPulseCombo(m,0,now));
        Assert.Equal(combo,Arena.NextPulseCombo(m,1,now));
        Arena.Move(m,0,"Pulse",now);
        m=Reload(m);
        Assert.Equal(1,m.Turn);
        Assert.Equal(27,m.Target);
        Assert.Null(Arena.PulsePreview(m,0,now));
        Assert.Equal(combo,Arena.PulsePreview(m,1,now));
        Assert.Equal(27,Arena.HitPreview(m,1,true,now));
        int energy=m.Energy;
        Assert.True(Arena.CanResumeTeam(m,1,now));
        Arena.Move(m,1,"Pulse",now.AddSeconds(1));
        m.CompletedUtc=now.AddSeconds(1);
        m=Reload(m);
        Assert.True(m.Finished);
        Assert.Equal(combo,m.ResolvedPulseCombo);
        Assert.Equal(0,m.Target);
        Assert.Equal(energy,m.Energy);
        var receipts=new HashSet<Guid>();
        foreach(var owner in owners)
        {
            int seat=Array.IndexOf(owners,owner);
            Assert.True(Arena.CanResumeTeam(m,seat,m.CompletedUtc.Value));
            Assert.Contains("Celebrate",Arena.Choices(m,seat,m.CompletedUtc.Value));
            var drop=RescueGold.ForVictory(owner,id,m.Mode,m.Finished,m.Abandoned,m.Energy,m.Target,owners,false);
            Assert.Equal(10,drop.coins);
            Assert.NotEqual(Guid.Empty,drop.receipt);
            Assert.True(receipts.Add(drop.receipt));
            Assert.Equal(drop.receipt,RescueGold.ForVictory(owner,id,m.Mode,m.Finished,m.Abandoned,
                m.Energy,m.Target,owners,false).receipt);
        }
    }

    [Fact]
    public void EveryPetFamilyCanFinishAPulseInEitherOrder()
    {
        var names=new HashSet<string>();
        var elements=new HashSet<string>();
        foreach(var pair in NextGenSoftware.OGEngine.Shared.CompanionGuide.PulsePairs)
        {
            Assert.True(names.Add(pair.name));
            elements.Add(pair.a);
            elements.Add(pair.b);
            Assert.Equal(pair.name,NextGenSoftware.OGEngine.Shared.CompanionGuide.PulsePair(pair.a,pair.b));
            Assert.Equal(pair.name,NextGenSoftware.OGEngine.Shared.CompanionGuide.PulsePair(pair.b,pair.a));
            Assert.Null(NextGenSoftware.OGEngine.Shared.CompanionGuide.PulsePair(pair.a,pair.a));
        }
        Assert.True(elements.SetEquals(new[]{"Fire","Water","Air","Earth","Ether","Nature","Light","Shadow","Lightning","Ice","Crystal","Rainbow"}));
        Assert.Null(NextGenSoftware.OGEngine.Shared.CompanionGuide.PulsePair(null,"Fire"));
    }

    [Fact]
    public async System.Threading.Tasks.Task OnlyOwnedEquippedCatalogueItemsBoostRescueHits()
    {
        var actor=Guid.NewGuid();
        var bag=new List<NextGenSoftware.OASIS.API.Core.Interfaces.IInventoryItem>();
        var worn=new Dictionary<string,string>();
        foreach(int code in new[]{400,408,106})
            Assert.True(await JourneyManager.DeliverLoot(actor,Guid.NewGuid(),code,(a,op,item)=>{
                bag.Add(item);
                return System.Threading.Tasks.Task.FromResult(true);
            }));
        Assert.Equal((0,0),JourneyManager.RescueEquipment(worn,bag));
        worn["Shield"]=bag[0].Id.ToString();
        worn["Chest"]=Guid.NewGuid().ToString();
        Assert.Equal((0,0),JourneyManager.RescueEquipment(worn,bag));
        worn["Ring 1"]=worn["Ring 2"]=bag[1].Id.ToString();
        bag[1].Properties["Attack"]=999;
        Assert.Equal((5,0),JourneyManager.RescueEquipment(worn,bag));
        worn["Weapon"]=bag[0].Id.ToString();
        worn["Chest"]=bag[2].Id.ToString();
        Assert.Equal((6,2),JourneyManager.RescueEquipment(worn,bag));
        bag[2].Quantity=0;
        Assert.Equal((6,0),JourneyManager.RescueEquipment(worn,bag));
        bag.Clear();
        Assert.True(await JourneyManager.DeliverPurchase(actor,0,(a,op,item)=>{
            bag.Add(item);
            worn["Weapon"]=item.Id.ToString();
            return System.Threading.Tasks.Task.FromResult(true);
        }));
        Assert.True(await JourneyManager.DeliverGear(actor,1,(a,op,item)=>{
            bag.Add(item);
            worn["Shield"]=item.Id.ToString();
            return System.Threading.Tasks.Task.FromResult(true);
        }));
        Assert.Equal((1,2),JourneyManager.RescueEquipment(worn,bag));
    }

    [Theory]
    [InlineData("Rescue","Pulse",3)]
    [InlineData("Rescue","Guard",2)]
    [InlineData("Restore","Love & Light",3)]
    [InlineData("Duel","Guard",0)]
    public void GearPreviewMatchesTurn(string mode,string action,int bonus)
    {
        var now=DateTime.UtcNow;
        var m=new Arena.Match {Mode=mode,Begun=true,Until=now.AddMinutes(5)};
        for(int i=0;i<2;i++) m.Players.Add(new Arena.Side { Owner=Guid.NewGuid(),
            Pets=new[]{Guid.NewGuid()},Elements=new[]{"Fire"},Levels=new[]{1} });
        int Hit()=>Arena.HitPreview(m,0,action!="Guard",now).Value;
        int baseline=Hit();
        m.Players[0].EquipmentPulse=3;
        m.Players[0].EquipmentGuard=2;
        Assert.Equal(baseline+bonus,Hit());
        Arena.Move(m,0,action,now);
        Assert.Equal(100-baseline-bonus,m.Target);
    }

    [Fact]
    public void NestedVisitsKeepOnlyAnActiveSharedTower()
    {
        var now=DateTime.UtcNow;
        PlaceVisitRecord Visit(string id,int seconds)=>new() {Id=Guid.NewGuid(),PlaceId=id,
            Category="Park",VisitedUtc=now.AddSeconds(-seconds)};
        var first=Guid.NewGuid();
        var second=Guid.NewGuid();
        var oak=Visit("oak",40);
        var visits=new Dictionary<Guid,List<PlaceVisitRecord>> {
            [first]=new(){Visit("glade",5),oak},
            [second]=new(){Visit("oak",30),Visit("grove",1)}
        };
        var original=Arena.SelectHabitats(visits,Guid.Empty,now);
        var site=Arena.SharedAnchor(original.Values,now);
        Assert.NotEqual(Guid.Empty,site);
        Assert.Same(oak,original[first]);
        visits[second].Add(Visit("glade",3));
        Assert.Equal("glade",Arena.SelectHabitats(visits,Guid.Empty,now)[first].PlaceId);
        Assert.Same(oak,Arena.SelectHabitats(visits,site,now)[first]);
        oak.VisitedUtc=now.AddSeconds(-91);
        Assert.Equal("glade",Arena.SelectHabitats(visits,site,now)[first].PlaceId);
        visits[first].Clear();
        visits[first].Add(Visit("other",0));
        var apart=Arena.SelectHabitats(visits,site,now);
        Assert.Equal(Guid.Empty,Arena.SharedAnchor(apart.Values,now));
        Assert.NotNull(apart[first]);
        visits[first].Clear();
        Assert.Null(Arena.SelectHabitats(visits,site,now)[first]);
    }

    [Fact]
    public void RescueBeamCanFinishWithoutTitanCastsAndNeverHelpsDuels()
    {
        var now=DateTime.UtcNow;
        var m=new Arena.Match {Mode="Rescue",Rival="Lost Dragon",BeamSite=Guid.NewGuid(),
            BeamLevel=1,Until=now.AddMinutes(10)};
        for(int i=0;i<2;i++)
            m.Players.Add(new Arena.Side { Owner=Guid.NewGuid(),Pets=new[]{Guid.NewGuid()},
                Elements=new[]{"Fire"},Levels=new[]{1} });
        Arena.CheckBeamHealth(m,true,now);
        var due=m.NextBeamUtc.Value;
        Arena.Move(m,0,"Begin",now);
        Assert.Equal(0,Arena.StarBeam(m,due.AddTicks(-1),100));
        m.Mode="Duel";
        Assert.Equal(0,Arena.StarBeam(m,due,100));
        m.Mode="Restore";
        Assert.Equal(0,Arena.StarBeam(m,due,1));
        m.Mode="Rescue";
        m.NextBeamUtc=due;
        m.Target=1;
        m.Energy=70;
        Arena.Move(m,0,"Heal",due);
        Assert.True(m.Finished);
        Assert.Equal(0,m.Target);
        Assert.Contains("Star Beam cleared 1",m.Message);
        Assert.Equal(0,Arena.StarBeam(m,due,100));
    }

    [Fact]
    public void TeamWardChangesWithEnemyAndCombinesWithVillage()
    {
        var match=new Arena.Match {Mode="Rescue",Rival="Lost Dragon",BeamSite=Guid.NewGuid(),BeamLevel=1};
        for(int i=0;i<2;i++)
            match.Players.Add(new Arena.Side { Owner=Guid.NewGuid(),WardElement="Fire",VillageSite=match.BeamSite,
                VillageRanks=new[]{1,0,0,0,0,0},Pets=new[]{Guid.NewGuid()},Elements=new[]{"Fire"},Levels=new[]{1} });
        Assert.Equal(12,Arena.TitanReply(match));
        Arena.Move(match,0,"Light Boss");
        Assert.Equal(8,Arena.TitanReply(match));
        match.Players[1].WardElement="Shadow";
        Assert.Equal(4,Arena.TitanReply(match));
        Arena.Move(match,0,"Love & Light");
        Assert.Equal(96,match.Energy);
        Assert.Contains("returns 4",match.Message);
    }
}

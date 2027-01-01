using System;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OGEngine.Shared;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public class PetTalentTests
{
    [Fact]
    public void ContributionFeedbackBelongsToTheViewerAndOnlyWhileCharging()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true,Until=now.AddMinutes(1)};
        for(int n=0;n<3;n++) m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Earth"},Pets=new Guid[1]});
        Assert.Null(HarmonyArenaManager.YouHelped(m,0,now));
        HarmonyArenaManager.Move(m,0,"Guard",now);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.True(HarmonyArenaManager.YouHelped(m,0,now));
        Assert.False(HarmonyArenaManager.YouHelped(m,1,now));
        Assert.False(HarmonyArenaManager.YouHelped(m,2,now));
        Assert.Null(HarmonyArenaManager.YouHelped(m,-1,now));
        Assert.Null(HarmonyArenaManager.YouHelped(m,3,now));
        Assert.Null(HarmonyArenaManager.YouHelped(m,0,m.Until));
        HarmonyArenaManager.Move(m,1,"Guard",now);
        Assert.Null(HarmonyArenaManager.YouHelped(m,0,now));
        Assert.Null(HarmonyArenaManager.YouHelped(m,2,now));
    }

    [Theory]
    [InlineData("Rescue")]
    [InlineData("Restore")]
    public void HarmonyWaveRequiresTwoHelpersAndSurvivesPassingTheTurn(string mode)
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode=mode,Begun=true,Until=now.AddMinutes(1),Energy=45};
        for(int i=0;i<2;i++) m.Players.Add(new HarmonyArenaManager.Side { Owner=Guid.NewGuid(),
            Elements=new[]{"Fire","Earth"},Pets=new Guid[2] });
        HarmonyArenaManager.Move(m,0,"Guard",now);
        HarmonyArenaManager.Move(m,1,"Switch",now);
        HarmonyArenaManager.Move(m,0,"Guard",now);
        Assert.Equal(1,HarmonyArenaManager.Teamwork(m,now));
        Assert.Null(HarmonyArenaManager.TeamCast(m,1,now));
        HarmonyArenaManager.Move(m,1,"Heal",now);
        Assert.Equal(2,HarmonyArenaManager.Teamwork(m,now));
        Assert.Null(HarmonyArenaManager.TeamCast(m,1,now));
        Assert.NotNull(HarmonyArenaManager.TeamCast(m,0,now));
        HarmonyArenaManager.Move(m,0,"Guard",now);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.Null(HarmonyArenaManager.TeamCast(m,1,m.Until));
        m.Target=25;
        var wave=HarmonyArenaManager.TeamCast(m,1,now);
        Assert.Equal((mode=="Restore"?24:25,20,0),(wave.Hit,wave.Healing,wave.Reply));
        var prior=m.Energy;
        HarmonyArenaManager.Move(m,1,"TeamCast",now);
        Assert.Equal(prior+20,m.Energy);
        Assert.Equal(25-wave.Hit,m.Target);
        Assert.Empty(m.LightCasters);
        Assert.True(m.HarmonyUsed);
        Assert.Empty(m.Players[1].PetCharges);
        Assert.Empty(m.Players[1].SpentSpells);
        Assert.Null(HarmonyArenaManager.TeamCast(m,0,now));
        Assert.Null(HarmonyArenaManager.Teamwork(m,now));
    }

    [Fact]
    public void HarmonyWaveRejectsSoloDuelsAndUnhelpfulHealing()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true,Until=now.AddMinutes(1)};
        m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Air"},Pets=new Guid[1]});
        Assert.Null(HarmonyArenaManager.Teamwork(m,now));
        m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Water"},Pets=new Guid[1]});
        HarmonyArenaManager.Move(m,0,"Heal",now);
        Assert.Equal(0,HarmonyArenaManager.Teamwork(m,now));
        foreach(var side in m.Players) m.Helpers.Add(side.Owner);
        m.Mode="Duel";
        Assert.Null(HarmonyArenaManager.TeamCast(m,1,now));
        m.Mode="Restore";
        m.Target=1;
        Assert.Null(HarmonyArenaManager.TeamCast(m,1,now));
        m.Energy=98;
        var wave=HarmonyArenaManager.TeamCast(m,1,now);
        Assert.Equal((0,2),(wave.Hit,wave.Healing));
    }

    [Fact]
    public void ArenaBuildRequiresBudgetAndParentsAndBothTwinSlots()
    {
        string[] book={"Shrink","Telekinesis","Spark","Heal"};
        int Build(params string[] skills)=>CompanionGuide.ArenaTraining(skills,book,new[]{"Shrink","Telekinesis"});
        Assert.Equal(0,Build("High Lift"));
        Assert.Equal(0,Build("Renewal","Quick Cast"));
        Assert.Equal(0,Build("Quick Cast","Twin Cast","Steady Lift","High Lift","Deep Healing"));
        Assert.Equal(0,CompanionGuide.ArenaTraining(new[]{"Deep Healing"},Array.Empty<string>(),new[]{"Spark",null}));
        int both=Build("Quick Cast","Twin Cast","Steady Lift","High Lift");
        Assert.Equal((24,0,16),CompanionGuide.ArenaSpellStats("Telekinesis",40,both));
        Assert.Equal((18,0,16),CompanionGuide.ArenaSpellStats("Shrink",40,both));
        int single=CompanionGuide.ArenaTraining(new[]{"Quick Cast","Twin Cast"},book,new[]{"Shrink",null});
        Assert.Equal((14,0,16),CompanionGuide.ArenaSpellStats("Shrink",40,single));
        Assert.Equal((34,0,0),CompanionGuide.ArenaSpellStats("Spark",40,Build("Gate Drive","Beacon")));
    }

    [Theory]
    [InlineData("Heal",50,36)]
    [InlineData("Heal",97,3)]
    [InlineData("Regeneration",50,28)]
    [InlineData("Protective Aura",50,18)]
    [InlineData("Resurrection",25,60)]
    [InlineData("Resurrection",26,0)]
    public void FrozenHealingBuildMatchesTurnAndNeverEnablesDuelSpells(string spell,int energy,int expected)
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Practice",Begun=true,Until=now.AddMinutes(2),Energy=energy};
        var side=new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Water"},Pets=new Guid[1],SpellBar=new[]{spell,null}};
        side.SpellTraining=CompanionGuide.ArenaTraining(new[]{"Deep Healing","Renewal","Light Shield","Second Dawn"},
            new[]{"Heal",spell},side.SpellBar);
        m.Players.Add(side);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        m.Mode="Duel";
        Assert.Empty(HarmonyArenaManager.Casts(m,0,now));
        m.Mode="Practice";
        var casts=HarmonyArenaManager.Casts(m,0,now);
        if(expected==0) { Assert.Empty(casts); return; }
        var cast=Assert.Single(casts);
        Assert.Equal(expected,cast.Healing);
        HarmonyArenaManager.Move(m,0,cast.Action,now);
        Assert.Equal(energy+expected,m.Energy);
        Assert.Empty(HarmonyArenaManager.Casts(m,0,now));
    }

    [Theory]
    [InlineData("1000",1,true)]
    [InlineData("1100",4,false)]
    [InlineData("1100",5,true)]
    [InlineData("3330",100,false)]
    [InlineData("3320",35,true)]
    [InlineData("4000",100,false)]
    [InlineData("00a0",100,false)]
    [InlineData("000",10,false)]
    [InlineData(null,1,false)]
    public void Budget(string ranks,int level,bool expected) =>
        Assert.Equal(expected,CompanionGuide.ValidTalents(ranks,level));

    [Fact]
    public void OnlyActivePetBoostsPreviewAndTurn()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match { Mode="Practice", Begun=true, Until=now.AddMinutes(2), Energy=60, Target=100 };
        var side=new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Fire","Fire"},Pets=new Guid[2]};
        m.Players.Add(side);
        var hit=HarmonyArenaManager.HitPreview(m,0,true,now).Value;
        int heal=HarmonyArenaManager.HealGain(m,0);
        side.Talents=new[]{"3000","0030"};
        Assert.Equal(hit+3,HarmonyArenaManager.HitPreview(m,0,true,now));
        Assert.Equal(heal,HarmonyArenaManager.HealGain(m,0));
        side.Active=1;
        Assert.Equal(heal+3,HarmonyArenaManager.HealGain(m,0));
        Assert.Equal(hit,HarmonyArenaManager.HitPreview(m,0,true,now));
        side.Active=0;
        HarmonyArenaManager.Move(m,0,"Pulse",now);
        Assert.Equal(100-hit-3,m.Target);
    }

    [Theory]
    [InlineData("300",10,true)]
    [InlineData("300",9,false)]
    [InlineData("320",20,true)]
    [InlineData("330",100,false)]
    [InlineData("400",100,false)]
    [InlineData("0030",100,false)]
    [InlineData(null,100,false)]
    public void MagicIsLevelBounded(string ranks,int level,bool valid)
        =>Assert.Equal(valid,CompanionGuide.ValidMagic(ranks,level));

    [Fact]
    public void PetMagicUnlocksAndStacksWithoutChangingOldMatches()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Practice",Begun=true,Until=now.AddMinutes(2),Energy=60,Target=100};
        var side=new HarmonyArenaManager.Side {Talents=new[]{"0000","3000"},Pets=new Guid[2]};
        m.Players.Add(side);
        side.PetCharges[0]="Pulse";
        side.PetCharges[1]="Pulse";
        Assert.Null(HarmonyArenaManager.PetCast(m,0,now));
        side.PetMagic=new[]{"023","300"};
        Assert.Equal("Charged",HarmonyArenaManager.PowerState(m,0,now));
        var cast=HarmonyArenaManager.PetCast(m,0,now);
        Assert.Equal("Life Tree",cast.Spell);
        Assert.Equal(9,cast.Healing);
        side.PetMagic[0]="003";
        Assert.Equal(cast.Reply+6,HarmonyArenaManager.PetCast(m,0,now).Reply);
        side.Active=1;
        cast=HarmonyArenaManager.PetCast(m,0,now);
        Assert.Equal("Starburst",cast.Spell);
        Assert.Equal(39,cast.Hit);
        Assert.Equal(0,cast.Healing);
    }

    [Fact]
    public void RescueSetupUsesActivePairAndHonoursPriorityAndSurvival()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true,Until=now.AddMinutes(2),Turn=2,Energy=80};
        foreach(var element in new[]{"Earth","Air","Water"})
            m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{element},Pets=new Guid[1]});
        string Read(int viewer=2)=>HarmonyArenaManager.NextPulseCombo(m,viewer,now);
        Assert.Equal("Nature",Read());
        m.Players[0].StoneSkin=true;
        m.Players[2].Purify=true;
        Assert.Equal("Lifespring",Read(0));
        Assert.Null(Read(1));
        m.SpringUsed=true;
        Assert.Equal("Nature",Read());
        m.Players[1].Elements=new[]{"Air","Fire","Ether"};
        m.Charged.UnionWith(new[]{"Air","Fire","Ether"});
        Assert.Equal("Cosmic",Read());
        Assert.Equal(3,m.Charged.Count);
        m.CosmicUsed=true;
        m.Players[0].Elements=new[]{"Fire"};
        m.Players[2].Elements=new[]{"Fire"};
        foreach(var side in m.Players) side.Fireball=true;
        m.FireCasters.Add(m.Players[1].Owner);
        Assert.Equal("Meteor Shower",Read());
        Assert.Single(m.FireCasters);
        m.FireCasters.Add(m.Players[0].Owner);
        Assert.Null(Read());
        m.FireCasters.Remove(m.Players[0].Owner);
        m.Energy=16;
        Assert.Null(Read());
        m.Energy=80;
        m.Round=39;
        Assert.Null(Read());
        m.Round=0;
        m.Target=1;
        Assert.Null(Read());
        m.Target=100;
        m.Mode="Restore";
        Assert.Null(Read());
    }

    [Fact]
    public void MeteorRequiresDistinctFireballOwnersAndOnlyTriggersOnce()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match { Mode="Rescue", Begun=true, Until=now.AddMinutes(2), Energy=100, Target=500 };
        for(int i=0;i<3;i++)
            m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Fireball=true,Elements=new[]{"Fire"},Pets=new Guid[1]});
        m.FireCasters.Add(m.Players[1].Owner);
        Assert.Null(HarmonyArenaManager.PulsePreview(m,0,now));
        m.FireCasters.Add(m.Players[2].Owner);
        m.Players[1].Fireball=false;
        Assert.Null(HarmonyArenaManager.PulsePreview(m,0,now));
        m.Players[1].Fireball=true;
        Assert.Equal("Meteor Shower",HarmonyArenaManager.PulsePreview(m,0,now));
        Assert.Equal(2,m.FireCasters.Count);
        int hit=HarmonyArenaManager.HitPreview(m,0,true,now).Value;
        HarmonyArenaManager.Move(m,0,"Pulse",now);
        Assert.Equal(500-hit,m.Target);
        Assert.True(m.MeteorUsed);
        Assert.Null(HarmonyArenaManager.PulsePreview(m,m.Turn,now));
    }

    [Theory]
    [InlineData("Water","Earth","Lifespring")]
    [InlineData("Earth","Water","Lifespring")]
    [InlineData("Air","Fire","Firestorm")]
    [InlineData("Fire","Air","Firestorm")]
    public void CrossPlayerLinkSurvivesReloadAndResolvesOnce(string first,string next,string combo)
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match { Mode="Rescue", Begun=true, Until=now.AddMinutes(2), Energy=80 };
        foreach(var element in new[]{first,next})
            m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Gust=true,Fireball=true,StoneSkin=true,Purify=true,
                Talents=new[]{"0021"},Elements=new[]{element},Pets=new Guid[1]});
        Assert.Equal(combo,HarmonyArenaManager.NextPulseCombo(m,0,now));
        Assert.Equal(combo,HarmonyArenaManager.NextPulseCombo(m,1,now));
        Assert.Equal(0,m.Round);
        Assert.Empty(m.FireCasters);
        HarmonyArenaManager.Move(m,0,"Pulse",now);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        var source=m.LastPulseOwner;
        m.LastPulseOwner=m.Players[1].Owner;
        Assert.NotEqual(combo,HarmonyArenaManager.PulsePreview(m,1,now));
        m.LastPulseOwner=source;
        m.Mode="Practice";
        Assert.NotEqual(combo,HarmonyArenaManager.PulsePreview(m,1,now));
        m.Mode="Rescue";
        Assert.Equal(combo,HarmonyArenaManager.PulsePreview(m,1,now));
        int hit=HarmonyArenaManager.HitPreview(m,1,true,now).Value;
        Assert.Equal(combo=="Lifespring"?29:41,hit);
        HarmonyArenaManager.Move(m,1,"Pulse",now);
        Assert.Equal(combo,m.ResolvedPulseCombo);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.Equal(combo,m.ResolvedPulseCombo);
        Assert.Equal(100-19-hit,m.Target);
        Assert.Equal(combo=="Lifespring"?66:48,m.Energy);
        Assert.NotEqual(combo,HarmonyArenaManager.PulsePreview(m,0,now));
        Assert.Equal(combo,m.ResolvedPulseCombo);
        HarmonyArenaManager.Move(m,0,"Guard",now);
        Assert.Null(m.ResolvedPulseCombo);
    }

    [Theory]
    [InlineData("Telekinesis",15,0,3)]
    [InlineData("Shrink",11,0,0)]
    [InlineData("Spark",29,0,16)]
    [InlineData("Lantern",15,11,11)]
    [InlineData("Heal",0,25,0)]
    [InlineData("Regeneration",7,19,0)]
    [InlineData("Protective Aura",9,11,0)]
    [InlineData("Resurrection",0,43,0)]
    [InlineData("Divine Restoration",0,33,0)]
    public void EquippedSpellUsesPetRanksAndSpendsOneCharge(string spell,int hit,int heal,int reply)
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match { Mode="Rescue", Begun=true, Until=now.AddMinutes(2), Energy=20 };
        m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Water"},Talents=new[]{"1110"},
            SpellBar=new[]{"Unknown",spell},Pets=new Guid[1]});
        var cast=Assert.Single(HarmonyArenaManager.Casts(m,0,now));
        Assert.Equal(("Cast2",spell,hit,heal,reply),(cast.Action,cast.Spell,cast.Hit,cast.Healing,cast.Reply));
        HarmonyArenaManager.Move(m,0,cast.Action,now);
        Assert.Equal(100-hit,m.Target);
        Assert.Equal(20+heal-reply,m.Energy);
        var copy=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.Empty(HarmonyArenaManager.Casts(copy,0,now));
    }

    [Fact]
    public void TitanRequiresLightEvenAfterSpellAndBlocksOtherSeats()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Restore",Begun=true,Until=now.AddMinutes(2),Target=9};
        for(int i=0;i<2;i++) m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Water"},
            SpellBar=new[]{"Spark","Resurrection"},Pets=new Guid[1]});
        Assert.Empty(HarmonyArenaManager.Casts(m,1,now));
        Assert.Empty(HarmonyArenaManager.Casts(m,0,m.Until));
        Assert.Equal(8,Assert.Single(HarmonyArenaManager.Casts(m,0,now)).Hit);
        HarmonyArenaManager.Move(m,0,"Cast1",now);
        Assert.Equal(1,m.Target);
        Assert.Empty(m.LightCasters);
        Assert.Empty(HarmonyArenaManager.Casts(m,1,now));
        m.Mode="Duel";
        m.Target=100;
        Assert.Empty(HarmonyArenaManager.Casts(m,1,now));
    }

    [Theory]
    [InlineData("3000","Starburst")]
    [InlineData("0300","Moon Guard")]
    [InlineData("0030","Bloom")]
    [InlineData("0003","Echo")]
    [InlineData("3300","Comet Shell")]
    [InlineData("3030","Sunrise")]
    [InlineData("3003","Starfall")]
    [InlineData("0330","Safe Haven")]
    [InlineData("0303","Mirror Wall")]
    [InlineData("0033","Spring Tide")]
    public void EachPetHasItsOwnChargeAcrossSwitchAndReload(string points,string expected)
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match { Mode="Practice", Begun=true, Until=now.AddMinutes(2), Energy=70 };
        var side=new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Water","Fire"},Talents=new[]{points,"3000"},
            SpellBar=new[]{"Spark"},Pets=new Guid[2]};
        m.Players.Add(side);
        Assert.Null(HarmonyArenaManager.PetCast(m,0,now));
        Assert.Equal("Uncharged",HarmonyArenaManager.PowerState(m,0,now));
        HarmonyArenaManager.Move(m,0,"Cast1",now);
        Assert.Equal("Charged",HarmonyArenaManager.PowerState(m,0,now));
        var preview=HarmonyArenaManager.PetCast(m,0,now);
        Assert.Equal(expected,preview.Spell);
        Assert.True(CompanionGuide.IsPetUltimate(expected));
        Assert.Equal(20+side.Rank(0)*6+side.Rank(3)*6,preview.Hit);
        HarmonyArenaManager.Move(m,0,"Switch",now);
        Assert.Null(HarmonyArenaManager.PetCast(m,0,now));
        HarmonyArenaManager.Move(m,0,"Switch",now);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.Equal("Charged",HarmonyArenaManager.PowerState(m,0,now));
        Assert.Equal(preview,HarmonyArenaManager.PetCast(m,0,now));
        int energy=m.Energy,target=m.Target;
        HarmonyArenaManager.Move(m,0,"PetCast",now);
        Assert.Equal(energy+preview.Healing-preview.Reply,m.Energy);
        Assert.Equal(target-preview.Hit,m.Target);
        Assert.Null(HarmonyArenaManager.PetCast(m,0,now));
        Assert.Contains(0,m.Players[0].SpentPetMoves);
        Assert.Equal("Spent",HarmonyArenaManager.PowerState(m,0,now));
    }
    [Fact]
    public void NextPowerFollowsSwitchOrderWithoutConsumingATurn()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Practice",Begun=true,Until=now.AddMinutes(2)};
        var side=new HarmonyArenaManager.Side {Pets=new Guid[3],Talents=new[]{"3000","0030","1111"}};
        m.Players.Add(side);
        side.PetCharges[0]="Pulse";
        side.SpentPetMoves.Add(1);
        string Next()=>HarmonyArenaManager.PowerState(m,0,now,next:true);
        Assert.Equal("Spent",Next());
        Assert.Equal(0,side.Active);
        side.Active=1;
        Assert.Equal("Locked",Next());
        side.Active=2;
        Assert.Equal("Charged",Next());
        Assert.Single(side.PetCharges);
        Assert.Equal(0,m.Round);
        side.Pets=new Guid[2];
        Assert.Null(Next());
        side.Active=0;
        side.Pets=new Guid[1];
        side.Talents=new[]{"3000"};
        Assert.Null(Next());
    }

    [Fact]
    public void PowerStateIsPrivateAndIndependentOfTurn()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match { Mode="Rescue", Begun=true, Until=now.AddMinutes(2) };
        m.Players.Add(new HarmonyArenaManager.Side { Talents=new[]{"1111"} });
        var other=new HarmonyArenaManager.Side { Talents=new[]{"3000","0030"} };
        m.Players.Add(other);
        other.PetCharges[0]="Pulse";
        Assert.Equal("Locked",HarmonyArenaManager.PowerState(m,0,now));
        Assert.Equal("Charged",HarmonyArenaManager.PowerState(m,1,now));
        Assert.Null(HarmonyArenaManager.PetCast(m,1,now));
        other.Active=1;
        Assert.Equal("Uncharged",HarmonyArenaManager.PowerState(m,1,now));
        Assert.Null(HarmonyArenaManager.PowerState(m,-1,now));
        Assert.Null(HarmonyArenaManager.PowerState(m,1,m.Until));
        m.Mode="Duel";
        Assert.Null(HarmonyArenaManager.PowerState(m,1,now));
    }

    [Fact]
    public void PulseUnlockRequiresMasteryAndNeverBypassesTitan()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Restore",Begun=true,Until=now.AddMinutes(2),Target=100};
        var side=new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Water"},Talents=new[]{"2222"},Pets=new Guid[1]};
        m.Players.Add(side);
        HarmonyArenaManager.Move(m,0,"Love & Light",now);
        Assert.Null(HarmonyArenaManager.PetCast(m,0,now));
        side.Talents[0]="3003";
        Assert.Equal(39,HarmonyArenaManager.PetCast(m,0,now).Hit);
        m.Target=4;
        Assert.Equal(3,HarmonyArenaManager.PetCast(m,0,now).Hit);
        m.Mode="Duel";
        Assert.Null(HarmonyArenaManager.PetCast(m,0,now));
    }

    [Theory]
    [InlineData("Fire","Fireball",30,0,16)]
    [InlineData("Air","Gust",18,0,8)]
    [InlineData("Water","Purify",8,16,10)]
    [InlineData("Earth","Stone Skin",10,0,0)]
    public void JourneySpellFollowsPetAndSpendsOnce(string element,string name,int hit,int heal,int reply)
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match { Mode="Rescue", Begun=true, Until=now.AddMinutes(2), Energy=50 };
        var side=new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Ether",element},
            Pets=new Guid[2], SpellBar=new string[2]};
        m.Players.Add(side);
        side.Active=1;
        Assert.Empty(HarmonyArenaManager.Casts(m,0,now));
        side.Fireball=side.Gust=side.Purify=side.StoneSkin=true;
        side.Active=0;
        Assert.Empty(HarmonyArenaManager.Casts(m,0,now));
        side.Active=1;
        Assert.Equal("Cast1",Assert.Single(HarmonyArenaManager.Casts(m,0,now)).Action);
        side.SpellBar=new[]{"Spark","Shrink"};
        Assert.Equal(name,HarmonyArenaManager.Casts(m,0,now).Single(c=>c.Action=="Cast3").Spell);
        side.SpellBar[1]=null;
        var cast=HarmonyArenaManager.Casts(m,0,now).Single(c=>c.Action=="Cast2");
        Assert.Equal((name,hit,heal,reply),(cast.Spell,cast.Hit,cast.Healing,cast.Reply));
        HarmonyArenaManager.Move(m,0,cast.Action,now);
        Assert.Equal(100-hit,m.Target);
        Assert.Equal(50+heal-reply,m.Energy);
        Assert.Equal(name,side.PetCharges[1]);
        Assert.Equal("Spark",Assert.Single(HarmonyArenaManager.Casts(m,0,now)).Spell);
        Assert.Null(side.SpellBar[1]);
        m.Mode="Duel";
        Assert.Empty(HarmonyArenaManager.Casts(m,0,now));
    }

    [Theory]
    [InlineData("Fire","Air","Firestorm",38,0)]
    [InlineData("Air","Fire","Firestorm",50,0)]
    [InlineData("Earth","Water","Lifespring",16,32)]
    [InlineData("Water","Earth","Lifespring",18,16)]
    [InlineData("Fire","Fire","Meteor Shower",62,0)]
    public void DirectPartyCastsUsePreviewExactlyOnce(string first,string second,string link,int hit,int heal)
    {
        var now=DateTime.UtcNow;
        var match=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true,Until=now.AddMinutes(2),Energy=55};
        foreach(var element in new[]{first,second})
            match.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{element},
                SpellBar=new string[2],Pets=new Guid[1],Fireball=true,Gust=true,Purify=true,StoneSkin=true});
        HarmonyArenaManager.Move(match,0,"Cast1",now);
        Assert.Null(match.ResolvedPulseCombo);
        match=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(match));
        var cast=Assert.Single(HarmonyArenaManager.Casts(match,1,now));
        Assert.Equal(link,cast.SpellCombo);
        var finish=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(match));
        finish.Target=1;
        var capped=Assert.Single(HarmonyArenaManager.Casts(finish,1,now));
        Assert.Equal(1,capped.Hit);
        Assert.Equal(link,capped.SpellCombo);
        HarmonyArenaManager.Move(finish,1,capped.Action,now);
        Assert.Equal(capped.SpellCombo,finish.ResolvedPulseCombo);
        Assert.Equal((hit,heal),(cast.Hit,cast.Healing));
        int energy=match.Energy,target=match.Target;
        HarmonyArenaManager.Move(match,1,"Cast1",now);
        Assert.Equal(link,match.ResolvedPulseCombo);
        Assert.Equal(energy+heal-cast.Reply,match.Energy);
        Assert.Equal(target-hit,match.Target);
        Assert.NotEqual(link,HarmonyArenaManager.PulsePreview(match,0,now));
    }

    [Theory]
    [InlineData("Cast1","Pulse")]
    [InlineData("Pulse","Cast1")]
    public void MixedMeteorRequiresEverySeat(string first,string last)
    {
        var now=DateTime.UtcNow;
        var match=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true,Until=now.AddMinutes(2),Energy=100};
        for(int i=0;i<3;i++)
            match.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Fire"},
                SpellBar=new string[2],Pets=new Guid[1],Fireball=true});
        string Hint(int seat)=>HarmonyArenaManager.MeteorHint(match,seat,now);
        Assert.Contains("Meteor 0/3",Hint(0));
        Assert.Empty(Hint(-1));
        Assert.Empty(HarmonyArenaManager.MeteorHint(match,0,match.Until));
        HarmonyArenaManager.Move(match,0,first,now);
        Assert.Contains("Your spark",Hint(0));
        Assert.Contains("Use Fire Pulse",Hint(1));
        Assert.Contains("on your turn",Hint(2));
        match.Players[2].Elements=new[]{"Air","Fire"};
        Assert.Contains("Switch",Hint(2));
        match.Players[2].Active=1;
        Assert.Contains("on your turn",Hint(2));
        match.Players[2].Active=0;
        match.Players[2].Elements=new[]{"Fire"};
        Assert.Single(match.FireCasters);
        Assert.Equal(30,Assert.Single(HarmonyArenaManager.Casts(match,1,now)).Hit);
        HarmonyArenaManager.Move(match,1,"Cast1",now);
        Assert.False(match.MeteorUsed);
        Assert.Equal("Meteor Shower",HarmonyArenaManager.PulsePreview(match,2,now));
        HarmonyArenaManager.Move(match,2,last,now);
        Assert.Empty(Hint(0));
        Assert.True(match.MeteorUsed);
        Assert.Equal("Meteor Shower",match.ResolvedPulseCombo);
    }

    [Theory]
    [InlineData("Fire","Water","Steam")]
    [InlineData("Earth","Water","Nature")]
    [InlineData("Earth","Fire","Lava")]
    [InlineData("Air","Lightning","Thunder")]
    [InlineData("Water","Air","Storm")]
    [InlineData("Shadow","Light","Eclipse")]
    [InlineData("Ice","Ether","Aurora")]
    [InlineData("Crystal","Nature","Grove")]
    [InlineData("Light","Rainbow","Prism")]
    [InlineData("Fire","Fire",null)]
    public void ChargedPetLinksAcrossPlayersAndReload(string opener,string finisher,string expected)
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true,Until=now.AddMinutes(2),Energy=100,Target=100};
        foreach(var element in new[]{finisher,opener})
            m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{element},
                Talents=new[]{"3003"},SpellBar=new[]{"Spark"},Pets=new Guid[1]});
        HarmonyArenaManager.Move(m,0,"Cast1",now);
        HarmonyArenaManager.Move(m,1,"Pulse",now);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        m.Target=100;
        var preview=HarmonyArenaManager.PetCast(m,0,now);
        Assert.Equal(expected,preview.PetLink);
        Assert.Equal(expected==null?56:70,preview.Hit);
        m.LastPulseOwner=m.Players[0].Owner;
        Assert.Null(HarmonyArenaManager.PetCast(m,0,now).PetLink);
        m.LastPulseOwner=m.Players[1].Owner;
        m.Target=10;
        Assert.Equal(10,HarmonyArenaManager.PetCast(m,0,now).Hit);
        Assert.Equal(0,HarmonyArenaManager.PetCast(m,0,now).Reply);
        m.Target=100;
        HarmonyArenaManager.Move(m,0,"PetCast",now);
        Assert.Equal(100-preview.Hit,m.Target);
        Assert.Equal(expected,m.ResolvedPulseCombo);
        Assert.Equal(m.Players[0].Owner,m.LastPulseOwner);
        Assert.Equal(expected,HarmonyArenaManager.PetCast(m,1,now).PetLink);
        Assert.Contains(0,m.Players[0].SpentPetMoves);
    }

    [Fact]
    public void SpellbookPreservesSlotIdentityAcrossHealingAndReload()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Practice",Begun=true,Until=now.AddMinutes(2),Energy=100};
        var side=new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Fire"},Fireball=true,
            SpellBar=new[]{"Spark","Shrink"},Pets=new Guid[1]};
        side.ReserveSpells=HarmonyArenaManager.Reserve(new[]{"Spark","Heal","Heal","Telekinesis","Gust","Unknown","Resurrection"},side.SpellBar);
        Assert.Equal(new[]{"Heal","Resurrection","Telekinesis"},side.ReserveSpells);
        m.Players.Add(side);
        var slots=HarmonyArenaManager.Casts(m,0,now).ToDictionary(c=>c.Action,c=>c.Spell);
        Assert.Equal(4,slots.Count);
        Assert.Equal("Spark",slots["Cast1"]);
        Assert.Equal("Shrink",slots["Cast2"]);
        Assert.Equal("Fireball",slots["Cast3"]);
        Assert.Equal("Telekinesis",slots["Cast11"]);
        m.Energy=20;
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.Equal("Resurrection",HarmonyArenaManager.Casts(m,0,now).Single(x=>x.Action=="Cast9").Spell);
        HarmonyArenaManager.Move(m,0,"Cast6",now);
        Assert.Equal(44,m.Energy);
        Assert.Equal("Heal",m.Players[0].PetCharges[0]);
        Assert.DoesNotContain(HarmonyArenaManager.Casts(m,0,now),x=>x.Action=="Cast6" || x.Action=="Cast9");
        Assert.Equal("Telekinesis",HarmonyArenaManager.Casts(m,0,now).Single(x=>x.Action=="Cast11").Spell);
        m.Mode="Duel";
        Assert.Empty(HarmonyArenaManager.Casts(m,0,now));
    }
}
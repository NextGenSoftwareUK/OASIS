using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OGEngine.Shared;
using Xunit;
using CombatGame=NextGenSoftware.OASIS.API.Core.Managers.CompetitionManager.CombatGame;
using CombatMetric=NextGenSoftware.OASIS.API.Core.Managers.CompetitionManager.CombatMetric;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public class WorldJourneyTests
{
    [Fact]
    public void PresenceDistinguishesFirstVisitFromUnavailableOrUnreadableRenewal()
    {
        var now=DateTime.UtcNow;
        var load=new NextGenSoftware.OASIS.Common.OASISResult<IHolon>();
        Assert.Null(KarmaManager.OutdoorChecks(load,now));
        load.ErrorCode=NextGenSoftware.OASIS.Common.OASISResultErrorCodes.RecordNotFound;
        Assert.Empty(KarmaManager.OutdoorChecks(load,now));
        load.IsError=true;
        Assert.Empty(KarmaManager.OutdoorChecks(load,now));
        load.Exception=new TimeoutException();
        Assert.Null(KarmaManager.OutdoorChecks(load,now));

        var visit=Guid.NewGuid();
        const string key="ourworld.outdoor.v1";
        var record=new STARNETHolon(HolonType.GameSession){MetaData=new Dictionary<string,object>()};
        load=new(){Result=record};
        foreach(string bad in new[]{"null","", "{"})
        {
            record.MetaData[key]=bad;
            Assert.Null(KarmaManager.OutdoorChecks(load,now));
        }
        record.MetaData[key]=Newtonsoft.Json.JsonConvert.SerializeObject(new Dictionary<Guid,DateTime>{
            {visit,now.AddSeconds(-90)},{Guid.NewGuid(),now.AddSeconds(-91)},{Guid.NewGuid(),now.AddSeconds(1)}});
        Assert.Equal(visit,Assert.Single(KarmaManager.OutdoorChecks(load,now)).Key);
        load.IsWarning=true;
        Assert.Null(KarmaManager.OutdoorChecks(load,now));
    }

    [Fact]
    public async System.Threading.Tasks.Task OneFailedTeamReadCannotPublishAPartialPicker()
    {
        var actor=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var first=Guid.NewGuid();
        var second=Guid.NewGuid();
        var history=new Dictionary<string,object>{{"latestTeam",first.ToString()},{"previousTeams",second.ToString()}};
        var match=new HarmonyArenaManager.Match{Mode="Rescue",Until=now.AddMinutes(5)};
        match.Players.Add(new HarmonyArenaManager.Side{Owner=actor,Elements=new[]{"Fire"},Pets=new[]{Guid.NewGuid()}});
        var record=new STARNETHolon(HolonType.GameSession){Id=first,MetaData=new Dictionary<string,object>{
            {OwnedRecordTypes.EntityTypeKey,OwnedRecordTypes.HarmonyArena},
            {HarmonyArenaManager.Key,Newtonsoft.Json.JsonConvert.SerializeObject(match)}}};
        var good=new NextGenSoftware.OASIS.Common.OASISResult<(ProviderType Authority,IHolon Record)>
            {Result=(ProviderType.Default,record)};
        var other=new NextGenSoftware.OASIS.Common.OASISResult<(ProviderType Authority,IHolon Record)>{IsError=true};
        System.Threading.Tasks.Task<HarmonyArenaManager.Match> Load(Guid id)=>
            System.Threading.Tasks.Task.FromResult(HarmonyArenaManager.ResumeRecord(id==first?good:other));
        await Assert.ThrowsAsync<InvalidOperationException>(()=>HarmonyArenaManager.TeamChoicesAsync(history,actor,now,Load));
        other.IsError=false;
        Assert.Equal(first,Assert.Single(await HarmonyArenaManager.TeamChoicesAsync(history,actor,now,Load)).SessionId);
        record.MetaData[HarmonyArenaManager.Key]="null";
        Assert.Throws<Newtonsoft.Json.JsonException>(()=>HarmonyArenaManager.ResumeRecord(good));
    }

    [Fact]
    public void ResumeSkipsMissingRecordsButNeverReportsAnOutageAsAnEmptyTeamList()
    {
        var saved=new NextGenSoftware.OASIS.Common.OASISResult<(ProviderType Authority,IHolon Record)>();
        Assert.Null(HarmonyArenaManager.ResumeRecord(saved));
        saved.IsError=true;
        Assert.Throws<InvalidOperationException>(()=>HarmonyArenaManager.ResumeRecord(saved));
        saved.IsError=false;
        saved.IsWarning=true;
        Assert.Throws<InvalidOperationException>(()=>HarmonyArenaManager.ResumeRecord(saved));
        Assert.Throws<InvalidOperationException>(()=>HarmonyArenaManager.ResumeRecord(null));
    }

    [Theory]
    [InlineData(true,"guide","previousGuides","keeper")]
    [InlineData(false,"keeper","previousKeepers","guide")]
    public void EmptyRescueHistoryRequiresBothRoleBookmarksToBeAbsent(bool guide,string last,string earlier,string other)
    {
        var history=new Dictionary<string,object>{{other,Guid.NewGuid().ToString()}};
        var empty=CrossTimeManager.EmptyRescueHistory(history,guide);
        Assert.Equal("Empty",empty.Stage);
        Assert.Equal(Guid.Empty,empty.SessionId);
        Assert.Null(empty.Role);
        Assert.Empty(empty.Actions);
        Assert.Null(empty.RecentRescues);
        Assert.Null(CrossTimeManager.EmptyRescueHistory(null,guide));
        history[earlier]="broken";
        Assert.Null(CrossTimeManager.EmptyRescueHistory(history,guide));
        history.Remove(earlier);
        history[last]=Guid.NewGuid().ToString();
        Assert.Null(CrossTimeManager.EmptyRescueHistory(history,guide));
    }

    [Fact]
    public void AvatarDetailCombinesSavedSkillsWithoutChangingImportedRanksAndCardsRespectSharing()
    {
        var owner=Guid.NewGuid();
        var item=Guid.NewGuid();
        STARNETHolon Record(bool story,object state)=>new STARNETHolon(HolonType.Custom){
            Id=AvatarProgressionManager.SourceId(owner,story),ParentHolonId=owner,CreatedByAvatarId=owner,
            CustomHolonType=story?JourneyManager.Kind:"OurWorld.Character.v1",IsPublic=false,
            MetaData=new Dictionary<string,object>{{"payload",Newtonsoft.Json.JsonConvert.SerializeObject(state)}}};
        var character=Record(false,new {Gear=new {Helm=item.ToString()},Learned=new[]{"Heal","Spark"},
            Bar=new[]{"Heal",null},Talents=new[]{"Deep Healing"}});
        var journey=Record(true,new WorldJourney{Known=new List<string>{"6.0","6.1","8.0"}});
        var value=AvatarProgressionManager.Project(owner,character,journey);
        var detail=new AvatarDetail{Id=owner,Username="Moss",XP=80,Email="hidden@example.invalid",
            MetaData=new Dictionary<string,object>{{"other","keep"}}};
        detail.Skills.Fishing=7;
        detail.Inventory=new List<IInventoryItem>{new InventoryItem{Id=item,Name="Gold Hat",Quantity=1}};
        detail.Achievements=new List<IAchievement>{new Achievement{Name="First Walk",Description="private trail"}};
        detail.Spells.Add(new Spell{Name="Sunrise"});
        Assert.True(AvatarProgressionManager.Set(detail,value));
        Assert.False(AvatarProgressionManager.Set(detail,value));
        Assert.Equal("keep",detail.MetaData["other"]);
        Assert.Equal(7,detail.Skills.Fishing);
        Assert.Equal("Sunrise",detail.Spells.Single().Name);
        var reloaded=new AvatarDetail{MetaData=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,object>>(
            Newtonsoft.Json.JsonConvert.SerializeObject(detail.MetaData))};
        Assert.Equal("Heal",reloaded.GameProgression.EquippedSpells[0]);
        Assert.Equal("Deep Healing",reloaded.GameProgression.Specialisations.Single());
        Assert.Equal("Levitation",reloaded.GameProgression.Discoveries.Single(x=>x.Id=="6.1").Name);
        Assert.Equal("Technology",reloaded.GameProgression.Discoveries.Single(x=>x.Id=="8.0").Discipline);
        Assert.Null(AvatarManager.BuildPlayerCard(detail,HolonAccessRights.None));
        var fields=new Dictionary<string,HolonPermission>{{"Username",HolonPermission.Read}};
        var rights=new HolonAccessRights(HolonPermission.None,fields);
        var minimal=AvatarManager.BuildPlayerCard(detail,rights);
        Assert.Null(minimal.XP);
        Assert.Empty(minimal.Equipment);
        Assert.Empty(minimal.Spells);
        Assert.Empty(minimal.Trophies);
        Assert.Empty(minimal.Skills);
        Assert.Null(minimal.Portrait);
        foreach(var grant in new[]{"Equipment","Achievements","Spells","Skills","GameProgression","XP"})
        {
            var single=new Dictionary<string,HolonPermission>(fields){{grant,HolonPermission.Read}};
            var limited=AvatarManager.BuildPlayerCard(detail,new HolonAccessRights(HolonPermission.None,single));
            Assert.Equal(grant=="XP",limited.XP.HasValue);
            Assert.Equal(grant=="Equipment",limited.Equipment.Any());
            Assert.Equal(grant=="Achievements",limited.Trophies.Any());
            Assert.Equal(grant=="Skills" || grant=="GameProgression",limited.Skills.Any());
            Assert.Equal(grant=="Spells",limited.Spells.Contains("Sunrise"));
            Assert.Equal(grant=="GameProgression",limited.Spells.Contains("Heal (equipped)"));
        }
        foreach(var key in new[]{"XP","Equipment","Skills","GameProgression","Achievements","Spells"})
            fields[key]=HolonPermission.Read;
        var card=AvatarManager.BuildPlayerCard(detail,new HolonAccessRights(HolonPermission.None,fields));
        Assert.Equal(80,card.XP);
        Assert.Contains("Helm • Gold Hat",card.Equipment);
        Assert.Contains("Heal (equipped)",card.Spells);
        Assert.Contains("Sunrise",card.Spells);
        Assert.Contains("First Walk",card.Trophies);
        string json=Newtonsoft.Json.JsonConvert.SerializeObject(card);
        foreach(var secret in new[]{item.ToString(),owner.ToString(),"private trail","hidden@example.invalid","payload"})
            Assert.DoesNotContain(secret,json);
        character.IsPublic=true;
        Assert.Throws<FormatException>(()=>AvatarProgressionManager.Project(owner,character,journey));
        character.IsPublic=false;
        journey.CreatedByAvatarId=Guid.NewGuid();
        Assert.Throws<FormatException>(()=>AvatarProgressionManager.Project(owner,character,journey));
    }

    [Fact]
    public void SpecialisedCareStillNeedsAVisitAndAwardsOneTrainingDay()
    {
        var pet=new Pet{Element="Earth",Progress=new PetProgress(),Level=99,Experience=9840};
        var now=DateTime.UtcNow;
        var skills=new WorldJourney{Chapter=5,Known=new List<string>{"1.0","1.1","1.2","1.3","27.2",
            "26.0","26.1","26.2","26.3","26.4"}};
        var park=new PlaceVisitRecord{Category="Park",VisitedUtc=now.AddSeconds(-91)};
        string Care(string action,out int points)=>PetProgress.DailyCare(pet,action,now,skills,new[]{park},out points);
        Assert.Equal(KarmaManager.VisitCheckUnavailable,PetProgress.DailyCare(pet,"Explore",now,skills,null,out int offline));
        Assert.Equal(0,offline);
        Assert.Null(pet.Progress.ExploredUtc);
        Assert.Equal(0,pet.Progress.NatureDays);
        Assert.NotNull(Care("Explore",out var xp));
        Assert.Equal(0,xp);
        Assert.Equal(0,pet.Progress.Crystals);
        Assert.Null(Care("Feed",out xp));
        Assert.Equal(3,pet.Progress.Friendship);
        Assert.Null(Care("Train",out xp));
        Assert.Equal(65,xp);
        PetProgress.Award(pet,xp);
        Assert.Equal(9900,pet.Experience);
        Assert.NotNull(Care("Train",out xp));
        Assert.Equal(1,pet.Progress.Training);
        park.LastPresenceUtc=now;
        Assert.Null(Care("Explore",out xp));
        Assert.Equal(65,xp);
        Assert.NotNull(Care("Explore",out xp));
        Assert.Equal(1,pet.Progress.Crystals);
        Assert.Equal(1,pet.Progress.NatureDays);
        Assert.Equal(7,pet.Progress.Friendship);
    }

    [Fact]
    public void EveryJourneyBranchSupportsHybridBuildsAndDependencyAwareRefunds()
    {
        Assert.Equal(36,WorldJourney.Tree.Length);
        for(int b=0;b<WorldJourney.Tree.Length;b++)
        {
            int other=WorldJourney.Tree[b].Alternative;
            Assert.NotEqual(b,other);
            var state=new WorldJourney{Chapter=2};
            void Learn(int path,int tier)
            {
                Assert.True(state.Apply(WorldJourney.Key(path,tier),state.Revision,Guid.NewGuid()));
                Assert.True(state.Valid());
            }
            Learn(other,0);
            Learn(other,1);
            for(int t=2;t<5;t++) Learn(b,t);
            Assert.Equal(4,state.Refund(WorldJourney.Key(other,1)).Count);
            Learn(b,0);
            Learn(b,1);
            Assert.Single(state.Refund(WorldJourney.Key(other,1)));
            Assert.True(state.Apply("refund/"+WorldJourney.Key(other,1),state.Revision,Guid.NewGuid()));
            Assert.True(state.Valid());
            Assert.Contains(WorldJourney.Key(b,4),state.Known);
            Assert.Equal(2,state.Points());
            Assert.Contains(WorldJourney.Affinity,chapter=>chapter.Contains(b));
        }
    }

    [Fact]
    public void JourneyHealingOnlyBoostsTheCastersSharedCooperativeEnergy()
    {
        var state=new WorldJourney();
        Assert.Equal(0,HarmonyArenaManager.HealingTier(state));
        foreach(var key in new[]{"5.0","5.1","16.2"})
            Assert.True(state.Apply(key,state.Revision,Guid.NewGuid()));
        Assert.Equal(1,HarmonyArenaManager.HealingTier(state));
        Assert.True(state.Apply("16.3",state.Revision,Guid.NewGuid()));
        Assert.Equal(2,HarmonyArenaManager.HealingTier(state));
        state.Chapter=2;
        Assert.True(state.Apply("16.4",state.Revision,Guid.NewGuid()));
        Assert.Equal(3,HarmonyArenaManager.HealingTier(state));
        foreach(var mode in new[]{"Rescue","Restore","Duel","Practice"})
        for(int count=1;count<=4;count++)
        foreach(var tier in new[]{1,2,3,999})
        foreach(var energy in new[]{10,25,26,98,100})
        {
            var match=new HarmonyArenaManager.Match {Mode=mode,Begun=true,Energy=energy};
            for(int i=0;i<count;i++) match.Players.Add(new HarmonyArenaManager.Side{
                Owner=Guid.NewGuid(),Pets=new Guid[1],Elements=new[]{"Water"},Role="Healer"});
            int standard=HarmonyArenaManager.HealGain(match,0);
            match.Players[0].TeamHealingTier=tier;
            if(count>1 && mode!="Duel") Assert.Equal(standard,HarmonyArenaManager.HealGain(match,1));
            int bonus=count<2 || mode=="Duel" || mode=="Practice" || tier>3 ? 0 : tier==1?4:4+2*(count-1)+(tier==3 && energy<=25?4:0);
            int gain=HarmonyArenaManager.HealGain(match,0);
            Assert.Equal(Math.Min(100-energy,standard+bonus),gain);
            HarmonyArenaManager.Move(match,0,"Heal");
            Assert.Equal(energy+gain,match.Energy);
        }
        Assert.True(state.Apply("refund/5.1",state.Revision,Guid.NewGuid()));
        Assert.Equal(0,HarmonyArenaManager.HealingTier(state));
    }

    [Fact]
    public void HealPreviewMatchesTheWholeTurnEvenNearFullEnergy()
    {
        foreach(var mode in new[]{"Rescue","Restore","Practice","Duel"})
        foreach(var energy in new[]{1,60,95,99,100})
        foreach(var path in new[]{"Solar",""})
        foreach(var role in new[]{"Healer","Defender"})
        {
            var match=new HarmonyArenaManager.Match {Mode=mode,Begun=true,Turn=1,Energy=energy,Target=energy};
            for(int i=0;i<2;i++) match.Players.Add(new HarmonyArenaManager.Side{
                Owner=Guid.NewGuid(),Pets=new Guid[1],Elements=new[]{"Fire"},Evolutions=new[]{path},Role=role});
            int gain=HarmonyArenaManager.HealGain(match,1);
            int baseGain=mode=="Duel"?15:5;
            int roleBonus=(mode is "Rescue" or "Restore") && role=="Healer"?8:0;
            Assert.Equal(Math.Min(100-energy,baseGain+roleBonus+(path=="Solar"?5:0)),gain);
            HarmonyArenaManager.Move(match,1,"Heal");
            Assert.Equal(energy+gain,mode=="Duel"?match.Target:match.Energy);
            Assert.Equal(energy,mode=="Duel"?match.Energy:match.Target);
        }
    }

    [Fact]
    public void ExactInventoryGiftConservesStacksAndRetainsItemProperties()
    {
        var shell=new InventoryItem{Id=Guid.NewGuid(),Name="Shell",Quantity=5,Stack=true,
            Rarity="Rare",GameSource="Our World",PublishedSTARNETHolon=new byte[]{1,2},Properties=new(){{"colour","blue"}}};
        var other=new InventoryItem{Id=Guid.NewGuid(),Name="Shell",Quantity=8};
        var bag=new List<IInventoryItem>{other,shell};
        Assert.True(AvatarManager.PlanAvatarTransfer(bag,"Shell",shell.Id,2,out var left,out var sent));
        Assert.Same(other,left[0]);
        Assert.Equal(3,left[1].Quantity);
        Assert.Equal(shell.Id,left[1].Id);
        var gift=Assert.Single(sent);
        Assert.Equal(2,gift.Quantity);
        Assert.NotEqual(shell.Id,gift.Id);
        Assert.Equal("Rare",gift.Rarity);
        Assert.Equal("Our World",gift.GameSource);
        Assert.Equal(shell.PublishedSTARNETHolon,gift.PublishedSTARNETHolon);
        gift.PublishedSTARNETHolon[0]=3;
        Assert.Equal((byte)1,left[1].PublishedSTARNETHolon[0]);
        gift.Properties["colour"]="red";
        Assert.Equal("blue",left[1].Properties["colour"]);
        Assert.Equal(5,shell.Quantity);
        Assert.False(AvatarManager.PlanAvatarTransfer(bag,"Shell",shell.Id,6,out left,out sent));
        Assert.Null(left);
        Assert.Null(sent);
        Assert.False(AvatarManager.PlanAvatarTransfer(bag,"Shell",Guid.NewGuid(),1,out _,out _));
        Assert.False(AvatarManager.PlanAvatarTransfer(bag,"Shell",null,14,out _,out _));
        Assert.Equal(13,bag.Sum(x=>x.Quantity));
    }

    [Fact]
    public void LegacyNameGiftPreservesDifferentItemsAndNeverSplitsCollectibles()
    {
        var a=new InventoryItem{Id=Guid.NewGuid(),Name="Shell",Quantity=0,Rarity="Rare"};
        var b=new InventoryItem{Id=Guid.NewGuid(),Name="Shell",Quantity=3,Rarity="Common"};
        var bag=new List<IInventoryItem>{a,b};
        Assert.True(AvatarManager.PlanAvatarTransfer(bag,"shell",null,3,out var left,out var sent));
        Assert.Equal(1,Assert.Single(left).Quantity);
        Assert.Equal(new[]{"Rare","Common"},sent.Select(x=>x.Rarity).ToArray());
        Assert.Equal(new[]{1,2},sent.Select(x=>x.Quantity).ToArray());
        b.GeoNFTId=Guid.NewGuid();
        Assert.False(AvatarManager.PlanAvatarTransfer(bag,"Shell",b.Id,1,out _,out _));
        Assert.True(AvatarManager.PlanAvatarTransfer(bag,"Shell",b.Id,3,out left,out sent));
        Assert.Equal(b.GeoNFTId,Assert.Single(sent).GeoNFTId);
        Assert.Same(a,Assert.Single(left));
    }

    [Fact]
    public void TwinDailyChargesSurviveChangingWorldsAndEquipment()
    {
        var state=new WorldJourney();
        Assert.False(state.Apply("pulse",0,Guid.NewGuid()));
        Assert.False(state.Apply("snack/health",0,Guid.NewGuid()));
        Assert.True(state.Apply("picnic/Soup",0,Guid.NewGuid()));
        Assert.False(state.Apply("snack/karma",1,Guid.NewGuid()));
        var op=Guid.NewGuid();
        Assert.True(state.Apply("snack/health",1,op));
        Assert.True(state.Apply("snack/health",1,op));
        Assert.Equal(2,state.Revision);
        Assert.True(state.Apply("picnic/Fruit",2,Guid.NewGuid()));
        Assert.True(state.Apply("wear/Citrine",3,Guid.NewGuid()));
        Assert.True(state.Apply("pulse",4,Guid.NewGuid()));
        var loaded=Newtonsoft.Json.JsonConvert.DeserializeObject<WorldJourney>(Newtonsoft.Json.JsonConvert.SerializeObject(state));
        Assert.True(loaded.Valid());
        Assert.True(loaded.Apply("wear/None",5,Guid.NewGuid()));
        Assert.True(loaded.Apply("wear/Amethyst",6,Guid.NewGuid()));
        Assert.False(loaded.Apply("pulse",7,Guid.NewGuid()));
        Assert.False(loaded.Apply("snack/stamina",7,Guid.NewGuid()));
        Assert.False(loaded.Apply("snack/mana",7,Guid.NewGuid()));
        var tomorrow=DateTime.UtcNow.Date.AddDays(1);
        Assert.True(loaded.ReadyForGift("pulse",tomorrow));
        Assert.True(loaded.ReadyForGift("snack/stamina",tomorrow));
        Assert.False(loaded.ReadyForGift("snack/karma",tomorrow));
    }

    [Fact]
    public void TwinChoicesPersistAcrossWorldsWithoutGrantingPower()
    {
        var today=Newtonsoft.Json.JsonConvert.DeserializeObject<WorldJourney>("{}");
        Assert.True(today.Valid());
        int points=today.Points();
        var operation=Guid.NewGuid();
        Assert.True(today.Apply("wear/Rose Quartz",0,operation));
        Assert.True(today.Apply("wear/Rose Quartz",0,operation));
        Assert.False(today.Apply("wear/Amethyst",0,operation));
        Assert.Equal(1,today.Revision);
        Assert.True(today.Apply("picnic/Herbal Tea",1,Guid.NewGuid()));
        var dream=Newtonsoft.Json.JsonConvert.DeserializeObject<WorldJourney>(
            Newtonsoft.Json.JsonConvert.SerializeObject(today));
        Assert.True(dream.Valid());
        Assert.Equal("Rose Quartz",dream.Pendant);
        Assert.Equal("Herbal Tea",dream.Picnic);
        foreach(var action in new[]{"wear/","wear/unknown","picnic/","picnic/+999 mana","wear/Rose Quartz"})
            Assert.False(dream.Apply(action,2,Guid.NewGuid()));
        Assert.False(dream.Apply("wear/None",1,Guid.NewGuid()));
        Assert.True(dream.Apply("wear/None",2,Guid.NewGuid()));
        Assert.Equal("",dream.Pendant);
        Assert.Equal("Herbal Tea",dream.Picnic);
        Assert.Equal(points,dream.Points());
        Assert.Equal(0,dream.Progress);
        dream.Picnic="unsupported";
        Assert.False(dream.Valid());
    }

    [Fact]
    public void ArenaEvolutionTipsMatchPlayedMoves()
    {
        HarmonyArenaManager.Match Play(string path,string move,bool duel=true)
        {
            var game=new HarmonyArenaManager.Match{Mode=duel?"Duel":"Practice",Begun=true,
                Energy=50,PreviousElement="Earth"};
            foreach(var element in new[]{"Fire","Fire"})
                game.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),Elements=new[]{element},
                    Pets=new[]{Guid.NewGuid()},Evolutions=new[]{path}});
            HarmonyArenaManager.Move(game,0,move);
            return game;
        }
        Assert.Equal(70,Play("Solar","Heal").Energy);
        Assert.Equal(23,Play("Magma","Guard").Shield);
        Assert.Equal(78,Play("Inferno","Pulse").Target);
        Assert.Equal(81,Play("Prismatic","Pulse").Target);
        Assert.Equal(6,Play("","Pulse",false).Target-Play("Prismatic","Pulse",false).Target);
        Assert.Contains("off",CompanionGuide.EvolutionTip("Prismatic",true));
        Assert.Contains("Love & Light +3",CompanionGuide.EvolutionTip("Inferno",false,true));
        Assert.Equal("",CompanionGuide.EvolutionTip(null));
    }

    [Fact]
    public void SanctuaryGoalsMatchActualGrowthAndCappedAwards()
    {
        foreach(var (threshold,stage) in new[]{(10,"Juvenile"),(25,"Adult"),(50,"Elder"),(75,"Ancient"),(100,"Ascended")})
        {
            var pet=new Pet{Level=threshold-1,Experience=(threshold-1)*100-10};
            Assert.Equal($"10 XP to {stage} at level {threshold}",CompanionGuide.GrowthGoal(pet.Level,pet.Experience));
            int before=CompanionGuide.EarnedXp(pet.Level,pet.Experience);
            PetProgress.Award(pet,25);
            Assert.Equal(threshold,pet.Level);
            Assert.Equal(stage,PetProgress.Stage(pet.Level));
            Assert.Equal(threshold==100?10:25,CompanionGuide.EarnedXp(pet.Level,pet.Experience)-before);
        }
        Assert.Equal(500,CompanionGuide.EarnedXp(6,0));
        Assert.Contains("100 XP to level 7",CompanionGuide.GrowthGoal(6,0));
        Assert.DoesNotContain("XP",CompanionGuide.GrowthGoal(100,9900));
    }

    [Fact]
    public void NestSpeedRequiresConsecutiveObservationsDuringIncubation()
    {
        var start = DateTime.UtcNow;
        var due = start.AddHours(1);
        var nest = new PetNest { StartedUtc=start, ReadyUtc=due, LastNatureUtc=start.AddSeconds(-30) };
        nest.Warm(start.AddSeconds(-5));
        Assert.Equal(start.AddSeconds(-30),nest.LastNatureUtc.Value);
        nest.Warm(start);
        Assert.Equal(due,nest.ReadyUtc);
        nest.Warm(start.AddSeconds(30));
        Assert.Equal(due.AddSeconds(-30),nest.ReadyUtc);
        nest.Warm(start.AddSeconds(60),true);
        Assert.Equal(due.AddSeconds(-60),nest.ReadyUtc);
        nest.Warm(start.AddSeconds(90),true);
        Assert.Equal(due.AddSeconds(-120),nest.ReadyUtc);
        nest.Warm(start.AddSeconds(166),true);
        Assert.Equal(due.AddSeconds(-120),nest.ReadyUtc);
    }

    [Fact]
    public void ResumeFindsUnfinishedRescuesWithinTheCorrectPlayersRecentGates()
    {
        var now=DateTime.UtcNow;
        var actor=Guid.NewGuid();
        var newest=Guid.NewGuid();
        var older=Guid.NewGuid();
        var foreign=Guid.NewGuid();
        var history=new Dictionary<string,object>{{"keeper",newest},{"previousKeepers",$"{foreign},{older}"},
            {"guide",foreign},{"previousGuides",older.ToString()}};
        var gates=new Dictionary<Guid,CrossTimeManager.Gate>{
            [newest]=new(){Keeper=actor,Stage="Bloom",KeyCollected=true},
            [foreign]=new(){Keeper=Guid.NewGuid(),Guide=Guid.NewGuid(),Until=now.AddHours(1)},
            [older]=new(){Keeper=actor,Stage="Flood",Until=now.AddMinutes(1)}};
        Guid Resume(bool guide)=>CrossTimeManager.ResumeGateAsync(history,actor,guide,now,
            id=>System.Threading.Tasks.Task.FromResult(gates[id])).GetAwaiter().GetResult();
        Assert.Equal(older,Resume(false));
        Assert.Equal(Guid.Empty,Resume(true));
        gates[newest].KeyCollected=false;
        var choices=new List<RescueChoice>();
        Assert.Equal(older,CrossTimeManager.ResumeGateAsync(history,actor,false,now,
            id=>System.Threading.Tasks.Task.FromResult(gates[id]),choices).GetAwaiter().GetResult());
        Assert.Equal(2,choices.Count);
        Assert.Equal(older,choices[0].SessionId);
        Assert.Equal(60,choices[0].RemainingSeconds.Value);
        Assert.Equal(newest,choices[1].SessionId);
        Assert.False(choices[1].RemainingSeconds.HasValue);
        Assert.Equal(older,CrossTimeManager.ResumeGateAsync(history,actor,false,now,
            id=>System.Threading.Tasks.Task.FromResult(id==older?gates[id]:null)).GetAwaiter().GetResult());
        gates[newest].KeyCollected=true;
        gates[older].Until=now;
        Assert.Equal(newest,Resume(false));
        gates[older].Stage="Buried";
        Assert.Equal(older,Resume(false));
        gates[newest].KeyCollected=false;
        Assert.Equal(newest,Resume(false));
        gates[older].Keeper=Guid.NewGuid();
        gates[older].Guide=actor;
        Assert.Equal(older,Resume(true));
    }

    [Fact]
    public void TeamHistorySkipsExpiredAndForeignGamesAndKeepsLiveTeamsAheadOfReceipts()
    {
        var actor=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var ids=Enumerable.Range(0,5).Select(_=>Guid.NewGuid()).ToArray();
        var history=new Dictionary<string,object>{{"latestTeam",ids[0]},
            {"previousTeams","bad,"+ids[0]+","+string.Join(",",ids.Skip(1))}};
        var matches=ids.ToDictionary(id=>id,id=>new HarmonyArenaManager.Match { Mode="Duel",Until=now.AddMinutes(2) });
        foreach(var game in matches.Values) game.Players.Add(new HarmonyArenaManager.Side {Owner=actor});
        matches[ids[0]].Finished=true;
        matches[ids[0]].CompletedUtc=now;
        matches[ids[0]].Celebrated.Add(actor);
        matches[ids[0]].RewardMessages[actor]="Saved";
        matches[ids[1]].Players.Clear();
        matches[ids[2]].Until=now;
        var options=HarmonyArenaManager.TeamChoicesAsync(history,actor,now,
            id=>System.Threading.Tasks.Task.FromResult(matches[id])).GetAwaiter().GetResult();
        Assert.Equal(2,options.Length);
        Assert.Equal(ids[3],options[0].SessionId);
        Assert.Equal(120,options[0].SecondsRemaining);
        Assert.Equal(ids[0],options[1].SessionId);
        Assert.True(options[1].Celebrated);
        Assert.Empty(HarmonyArenaManager.TeamChoicesAsync(history,Guid.NewGuid(),now,
            id=>System.Threading.Tasks.Task.FromResult(matches[id])).GetAwaiter().GetResult());
    }

    [Fact]
    public void EarlierRescuesRemainPrivateAndUnclaimedRewardsPrecedeReceipts()
    {
        var actor=Guid.NewGuid();
        var now=new DateTime(2026,12,31,23,59,47,DateTimeKind.Utc);
        var ids=Enumerable.Range(0,15).Select(_=>Guid.NewGuid()).ToArray();
        var history=new Dictionary<string,object>{{"latestTeam",ids[0]},
            {"previousTeams",string.Join(",",ids.Skip(1).Take(3))},
            {"earlierTeams","bad,"+ids[0]+","+string.Join(",",ids.Skip(4))}};
        var games=ids.ToDictionary(id=>id,id=>new HarmonyArenaManager.Match{Mode="Rescue",Finished=true,CompletedUtc=now});
        foreach(var game in games.Values) game.Players.Add(new HarmonyArenaManager.Side{Owner=actor});
        games[ids[0]].Celebrated.Add(actor);
        games[ids[0]].RewardMessages[actor]="Saved";
        games[ids[4]].Players.Clear();
        games[ids[5]].Abandoned=true;
        games[ids[6]].CompletedUtc=now.AddDays(-1);
        games[ids[10]].Finished=false;
        games[ids[10]].Until=now.AddMinutes(3);
        var reads=new List<Guid>();
        var options=HarmonyArenaManager.TeamChoicesAsync(history,actor,now,id=>{
            reads.Add(id);
            return System.Threading.Tasks.Task.FromResult(games[id]);
        }).GetAwaiter().GetResult();
        Assert.Equal(ids.Take(12).ToArray(),reads.ToArray());
        Assert.Equal(0,options.First().CelebrationSecondsRemaining);
        Assert.Equal(0,options.Last().CelebrationSecondsRemaining);
        Assert.All(options.Where(o=>o.Finished && !o.Celebrated),o=>Assert.Equal(13,o.CelebrationSecondsRemaining));
        var afterReset=HarmonyArenaManager.TeamChoicesAsync(history,actor,now.AddSeconds(13),
            id=>System.Threading.Tasks.Task.FromResult(games[id])).GetAwaiter().GetResult();
        Assert.Equal(ids[10],Assert.Single(afterReset).SessionId);
        Assert.Equal(new[]{10,1,2,3,7,8,9,11,0}.Select(i=>ids[i]).ToArray(), options.Select(o=>o.SessionId).ToArray());
    }

    [Fact]
    public void ResumeTeamRecoversOnlyThePlayersOwnReceiptWithoutReopeningRewards()
    {
        var now = DateTime.UtcNow;
        var host = Guid.NewGuid();
        var friend = Guid.NewGuid();
        var match = new HarmonyArenaManager.Match { Mode="Rescue", Finished=true, CompletedUtc=now,
            Until=now.AddMinutes(-1) };
        match.Players.Add(new HarmonyArenaManager.Side{Owner=host});
        match.Players.Add(new HarmonyArenaManager.Side{Owner=friend});
        match.Celebrated.Add(host);
        Assert.False(HarmonyArenaManager.CanResumeTeam(match,0,now));
        match.RewardMessages[host]="Saved";
        Assert.True(HarmonyArenaManager.CanResumeTeam(match,0,now));
        Assert.Empty(HarmonyArenaManager.Choices(match,0,now));
        Assert.Equal(0,HarmonyArenaManager.CelebrationSecondsRemaining(match,0,now));
        Assert.True(HarmonyArenaManager.CanResumeTeam(match,1,now));
        Assert.Contains("Celebrate",HarmonyArenaManager.Choices(match,1,now));
        match.Celebrated.Add(friend);
        Assert.False(HarmonyArenaManager.CanResumeTeam(match,1,now));
        Assert.False(HarmonyArenaManager.CanResumeTeam(match,-1,now));
        Assert.False(HarmonyArenaManager.CanResumeTeam(match,0,now.Date.AddDays(1)));
        match.Abandoned=true;
        Assert.False(HarmonyArenaManager.CanResumeTeam(match,0,now));
    }

    [Fact]
    public void PersonalWeeklyProgressFollowsActiveThresholdsAndKeepsTheCatalogClean()
    {
        var tiers = CompetitionManager.ActiveLeagues(new(),CompetitionType.Karma,SeasonType.Weekly,DateTime.UtcNow);
        var bronze = tiers.First();
        var near = CompetitionManager.WeeklyProgress(bronze,tiers,990);
        Assert.Equal(990L,(long)near["weeklyKarma"]);
        Assert.Equal("Silver",near["nextLeague"]);
        Assert.Equal(10L,(long)near["karmaNeeded"]);
        Assert.Empty(bronze.Metadata);
        tiers[1].IsActive=false;
        tiers.Reverse();
        Assert.Equal("Gold",CompetitionManager.WeeklyProgress(bronze,tiers,990)["nextLeague"]);
        var highest = CompetitionManager.WeeklyProgress(tiers.First(),tiers,7100);
        Assert.False(highest.ContainsKey("nextLeague"));
        Assert.False(highest.ContainsKey("karmaNeeded"));
    }

    [Fact]
    public void WeeklyKarmaLeaguesRespectConfiguredCataloguesAndResetOnSunday()
    {
        var now = new DateTime(2026,12,26,23,59,59,DateTimeKind.Utc);
        List<League> Read(Dictionary<string,object> data) =>
            CompetitionManager.ActiveLeagues(data,CompetitionType.Karma,SeasonType.Weekly,now);
        var tiers = Read(new());
        Assert.Equal(5,tiers.Select(t=>t.Id).Distinct().Count());
        Assert.Equal(tiers.Select(t=>t.Id),Read(new()).Select(t=>t.Id));
        Assert.Equal(1L,tiers.First().MinScore);
        Assert.Equal(long.MaxValue,tiers.Last().MaxScore);
        for(int i=1;i<tiers.Count;i++) Assert.Equal(tiers[i-1].MaxScore+1,tiers[i].MinScore);
        Assert.Equal(LeagueType.Silver,tiers.Single(t=>t.MinScore<=1000 && t.MaxScore>=1000).LeagueType);
        var sunday = now.AddSeconds(1);
        Assert.Equal(sunday.AddTicks(-1),tiers.First().SeasonEnd.Value);
        var next = CompetitionManager.ActiveLeagues(new(),CompetitionType.Karma,SeasonType.Weekly,sunday);
        Assert.Equal(sunday,next.First().SeasonStart.Value);
        Assert.Empty(Read(new(){{"entries","[]"}}));
        Assert.Empty(Read(new(){{"entries","[{}]"}}));
        Assert.Equal("Custom",Read(new(){{"entries","[{'Name':'Custom','IsActive':true}]"}}).Single().Name);
        Assert.Empty(CompetitionManager.ActiveLeagues(new(),CompetitionType.Karma,SeasonType.Daily,now));
        Assert.Empty(CompetitionManager.ActiveLeagues(new(),CompetitionType.EggCollection,SeasonType.Weekly,now));
    }

    [Fact]
    public void SuccessfulTitanSealsFiveWispsOnceAndScoresOnlyWithinTheRun()
    {
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var game=new HarmonyArenaManager.Match{Mode="Rescue",Until=start.AddMinutes(30)};
        foreach(string element in new[]{"Fire","Water"})
            game.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),CastVisit=Guid.NewGuid(),
                Power=100,Elements=new[]{element},Pets=new[]{Guid.NewGuid()},Evolutions=new[]{"None"}});
        HarmonyArenaManager.Move(game,0,"Light Boss",start);
        HarmonyArenaManager.Move(game,0,"Love & Light",start.AddSeconds(1));
        Assert.Equal(4,game.Wisps.Count);
        Assert.Equal(1,game.Target);
        var id=Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(()=>HarmonyArenaManager.TitanResult(id,game));
        game=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(
            Newtonsoft.Json.JsonConvert.SerializeObject(game));
        game.CompletedUtc=start.AddSeconds(2);
        HarmonyArenaManager.Move(game,1,"Love & Light",game.CompletedUtc);
        var actor=game.Players[0].Owner;
        var match=CompetitionManager.NormalizeMatch(actor,HarmonyArenaManager.TitanResult(id,game),start.AddMinutes(1));
        Assert.Equal(7,match.Credits.Length);
        var card=CompetitionManager.ApplySprint(new(),start,actor,match).Value;
        Assert.Equal(4,card.Standings.Single(x=>x.Game=="OurWorld" && !x.Clan).Best);
        var sealedResult=CompetitionManager.SealMatch(new(),match);
        var again=CompetitionManager.NormalizeMatch(actor,HarmonyArenaManager.TitanResult(id,game),start.AddMinutes(1));
        Assert.Null(CompetitionManager.SealMatch(new(){{"entries",sealedResult.Json}},again).Json);
        Assert.NotNull(CompetitionManager.RecordedRescue.ForParticipant(match,actor,id,game.CompletedUtc.Value));
    }

    [Fact]
    public void TitanResultRequiresEveryCastAndUsesOneMatchForAllTeammates()
    {
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid();
        var m = new HarmonyArenaManager.Match { Mode="Restore", Begun=true, Finished=true,
            Target=0, Energy=12, Until=now.AddMinutes(10), CompletedUtc=now.AddSeconds(-1) };
        for(int i=0;i<2;i++)
            m.Players.Add(new HarmonyArenaManager.Side { Owner=Guid.NewGuid(), CastVisit=Guid.NewGuid() });
        m.LightCasters.Add(m.Players[0].Owner);
        Assert.Throws<InvalidOperationException>(()=>HarmonyArenaManager.TitanResult(id,m));
        m.LightCasters.Add(m.Players[1].Owner);
        var match = HarmonyArenaManager.TitanResult(id,m);
        var scores = CompetitionManager.CombatStandings(match.Credits,match.Roster,
            match.Start,match.End,null,CombatMetric.Rescue,false);
        foreach(var side in m.Players) Assert.Equal(1,scores[side.Owner]);
        var actor = m.Players[0].Owner;
        var completed = m.CompletedUtc.Value;
        var saved = CompetitionManager.SealMatch(new(),CompetitionManager.NormalizeMatch(actor,match,now));
        var replay = CompetitionManager.SealMatch(new(){{"entries",saved.Json}},saved.Value);
        var receipt = CompetitionManager.RecordedRescue.ForParticipant(replay.Value,actor,id,completed);
        Assert.Equal(actor,receipt.Credit.Actor);
        Assert.Null(CompetitionManager.RecordedRescue.ForParticipant(replay.Value,Guid.NewGuid(),id,completed));
        Assert.Null(CompetitionManager.RecordedRescue.ForParticipant(replay.Value,actor,Guid.NewGuid(),completed));
        Assert.Null(CompetitionManager.RecordedRescue.ForParticipant(replay.Value,actor,id,completed.AddTicks(1)));
        Assert.Null(CompetitionManager.RecordedRescue.ForParticipant(
            replay.Value with { Credits=Array.Empty<CompetitionManager.CombatCredit>() },actor,id,completed));
        m.Abandoned=true;
        Assert.Throws<InvalidOperationException>(()=>HarmonyArenaManager.TitanResult(id,m));
    }

    [Fact]
    public void FamilySprintOmitsShooterAndCombinedScoresWithoutChangingTheLedger()
    {
        var card=new CompetitionManager.SprintCard(DateTime.UtcNow,new CompetitionManager.SprintPlace[]{
            new("OurWorld","Monster",false,1,2,4,8),new("OurWorld","Monster",true,2,1,3,2),
            new("Shared","Monster",false,12,1,4,12),new("OQuake","Frag",false,7,1,7,7),
            new("ODoom","Monster",true,3,2,4,4),new("OurWorld","Frag",true,1,1,1,1)
        },"Clan"){RiftStoryEnabled=true};
        var family=CompetitionManager.VisibleSprint(card,false);
        Assert.False(family.RiftStoryEnabled);
        Assert.Equal(card.Standings.Take(2).ToArray(),family.Standings);
        Assert.Equal("Clan",family.WeeklyEntry);
        var full=CompetitionManager.VisibleSprint(card,true);
        Assert.True(full.RiftStoryEnabled);
        Assert.Equal(6,full.Standings.Length);
    }

    [Fact]
    public void MonsterBoardsRetainFasterRunsAndRespectMembershipAndFamilyAccess()
    {
        var a=Guid.NewGuid();
        var b=Guid.NewGuid();
        var clan=Guid.NewGuid();
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var id=Guid.NewGuid();
        var roster=new Dictionary<Guid,Guid>{{a,clan},{b,clan}};
        CompetitionManager.CombatCredit Kill(Guid player,int second,string name)=>new(id,Guid.NewGuid(),CombatGame.ODoom,
            player,CombatMetric.Monster,start.AddSeconds(second),name);
        var match=new CompetitionManager.CombatMatch(id,CombatGame.ODoom,start,start.AddMinutes(3),roster,
            new[]{Kill(a,0,"Imp"),Kill(a,1,"imp"),Kill(a,2,"Imp"),Kill(b,5,"Imp"),Kill(a,60,"Imp")});
        var cup=new List<TournamentParticipant>();
        CompetitionManager.ApplyCup(cup,a,start,start,"20261220",null,out _,clan,"Stars");
        var first=CompetitionManager.ApplySprint(new(),start,a,match,cup);
        var store=new Dictionary<string,object>{{"entries",first.Json}};
        var solo=first.Value.Species.Single(x=>!x.Clan);
        Assert.Equal("imp",solo.Species);
        Assert.Equal(3,solo.Best);
        Assert.Equal(2,solo.Competitors);
        Assert.Equal(3,first.Value.Species.Single(x=>x.Clan).Best);
        id=Guid.NewGuid();
        var next=match with {Match=id,Credits=new[]{Kill(a,0,"robot"),Kill(a,59,"robot")}};
        var saved=CompetitionManager.ApplySprint(store,start,a,next,cup);
        Assert.NotNull(saved.Json);
        store["entries"]=saved.Json;
        var replay=CompetitionManager.ApplySprint(store,start,b,next,cup);
        Assert.Null(replay.Json);
        var visible=CompetitionManager.VisibleSprint(replay.Value,true);
        Assert.Equal(2,visible.Species.Single(x=>!x.Clan && x.Species=="imp").Rank);
        Assert.Equal(2,visible.Species.Single(x=>!x.Clan && x.Species=="robot").LeadingScore);
        Assert.All(visible.Species.Where(x=>x.Clan),x=>Assert.Equal(0,x.Best));
        Assert.Empty(CompetitionManager.VisibleSprint(visible,false).Species);
        Assert.DoesNotContain(a.ToString(),Newtonsoft.Json.JsonConvert.SerializeObject(visible));
    }

    [Fact]
    public void PairedShooterSeatsUseOnlyVerifiedClansAtTheTimeOfTheEvent()
    {
        var a=Guid.NewGuid(); var b=Guid.NewGuid(); var clan=Guid.NewGuid(); var id=Guid.NewGuid();
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var cup=new List<TournamentParticipant>();
        CompetitionManager.ApplyCup(cup,a,start,start.AddSeconds(5),"20261220",null,out _,clan,"Stars");
        CompetitionManager.ApplyCup(cup,b,start,start.AddSeconds(10),"20261220",null,out _,Guid.NewGuid(),"Moon");
        CompetitionManager.CombatCredit Kill(int second,bool frag)=>new(id,Guid.NewGuid(),CombatGame.OQuake,
            a,frag?CombatMetric.Frag:CombatMetric.Monster,start.AddSeconds(second),frag?null:"monster_test",Opponent:frag?b:Guid.Empty);
        var match=new CompetitionManager.CombatMatch(id,CombatGame.OQuake,start,start.AddMinutes(1),
            new Dictionary<Guid,Guid>{{a,Guid.Empty},{b,Guid.Empty}},
            new[]{Kill(2,false),Kill(6,false),Kill(7,true),Kill(11,true)});
        var board=CompetitionManager.ApplySprint(new(),start,a,match,cup).Value;
        foreach(var metric in new[]{"Monster","Frag"})
        {
            Assert.Equal(1,board.Standings.Single(x=>x.Game=="OQuake" && x.Clan && x.Metric==metric).Best);
            Assert.Equal(2,board.Standings.Single(x=>x.Game=="OQuake" && !x.Clan && x.Metric==metric).Best);
        }
        Assert.Equal(Guid.Empty,match.Roster[a]);
        var mismatch=match with {Roster=new Dictionary<Guid,Guid>{{a,Guid.NewGuid()},{b,Guid.Empty}}};
        var blocked=CompetitionManager.ApplySprint(new(),start,a,mismatch,cup).Value;
        Assert.All(blocked.Standings.Where(x=>x.Clan),x=>Assert.Equal(0,x.Best));
    }

    [Fact]
    public void WeeklySprintRestoresMaximaAcrossGamesWithoutLeakingRosterOrCountingReplays()
    {
        var a=Guid.NewGuid();
        var b=Guid.NewGuid();
        var clan=Guid.NewGuid();
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var end=start.AddDays(7);
        var id=Guid.NewGuid();
        var roster=new Dictionary<Guid,Guid>{{a,clan},{b,clan}};
        CompetitionManager.CombatCredit Kill(Guid player,int second)=>new(id,Guid.NewGuid(),CombatGame.ODoom,
            player,CombatMetric.Monster,end.AddSeconds(second),"imp");
        var match=new CompetitionManager.CombatMatch(id,CombatGame.ODoom,end.AddMinutes(-1),end.AddMinutes(1),
            roster,new[]{Kill(a,-4),Kill(a,-2),Kill(b,-1),Kill(b,0)});
        var cup=new List<TournamentParticipant>();
        foreach(var player in roster.Keys)
            CompetitionManager.ApplyCup(cup,player,start,start,"20261220",null,out _,clan,"Stars");
        var first=CompetitionManager.ApplySprint(new(),start,a,match,cup);
        var store=new Dictionary<string,object>{{"entries",first.Json}};
        Assert.Null(CompetitionManager.ApplySprint(store,start,b,match,cup).Json);
        var quake=match with {Game=CombatGame.OQuake,Credits=match.Credits.Select(x=>x with {Game=CombatGame.OQuake}).ToArray()};
        var second=CompetitionManager.ApplySprint(store,start,a,quake,cup);
        store["entries"]=second.Json;
        var card=CompetitionManager.ApplySprint(store,start,b,null).Value;
        var shared=card.Standings.Single(x=>x.Game=="Shared" && !x.Clan);
        Assert.Equal(1,shared.Best);
        Assert.Equal(2,shared.Rank);
        Assert.Equal(2,shared.LeadingScore);
        Assert.Equal(2,shared.Competitors);
        Assert.Equal(3,card.Standings.Single(x=>x.Game=="Shared" && x.Clan).LeadingScore);
        Assert.DoesNotContain(a.ToString(),Newtonsoft.Json.JsonConvert.SerializeObject(card));
        var next=CompetitionManager.ApplySprint(new(),end,b,match).Value;
        Assert.Equal(1,next.Standings.Single(x=>x.Game=="Shared" && !x.Clan).Best);
        Assert.Equal("Open",next.WeeklyEntry);
        Assert.Equal(0,next.Standings.Single(x=>x.Game=="Shared" && x.Clan).Competitors);
        var renewed=new List<TournamentParticipant>();
        CompetitionManager.ApplyCup(renewed,b,end,end,"20261227",null,out _,clan,"Stars");
        var fresh=CompetitionManager.ApplySprint(new(),end,b,match,renewed).Value;
        Assert.Equal(1,fresh.Standings.Single(x=>x.Game=="Shared" && x.Clan).Best);
    }

    [Fact]
    public void TimedCombatKeepsOneBestRunPerCompetitorAcrossGamesAndMatches()
    {
        var a=Guid.NewGuid();
        var b=Guid.NewGuid();
        var clan=Guid.NewGuid();
        var roster=new Dictionary<Guid,Guid>{{a,clan},{b,clan}};
        var start=DateTimeOffset.Parse("2026-12-20T00:00:00Z");
        var end=start.AddMinutes(5);
        var minute=TimeSpan.FromMinutes(1);
        var kill=new CompetitionManager.CombatCredit(Guid.NewGuid(),Guid.NewGuid(),CombatGame.ODoom,
            a,CombatMetric.Monster,start,"imp");
        CompetitionManager.CombatCredit At(int second)=>kill with {Event=Guid.NewGuid(),At=start.AddSeconds(second)};
        var rows=new[]{At(60),At(61),At(59),kill,kill,At(10) with {Actor=b},
            At(30) with {Match=Guid.NewGuid()},At(31) with {Game=CombatGame.OQuake,Species="ogre"},
            At(300),At(-1)};
        var solo=CompetitionManager.CombatStandings(rows,roster,start,end,null,CombatMetric.Monster,false,runLength:minute);
        Assert.Equal(2,solo[a]);
        Assert.Equal(1,solo[b]);
        Assert.Equal(3,CompetitionManager.CombatStandings(rows.Reverse(),roster,start,end,CombatGame.ODoom,
            CombatMetric.Monster,true,"imp",minute)[clan]);
        Assert.Equal(6,CompetitionManager.CombatStandings(rows,roster,start,end,null,CombatMetric.Monster,false)[a]);
        Assert.Throws<ArgumentException>(()=>CompetitionManager.CombatStandings(rows,roster,start,end,null,
            CombatMetric.Rescue,false,runLength:minute));
        Assert.Throws<ArgumentException>(()=>CompetitionManager.CombatStandings(rows,roster,start,end,null,
            CombatMetric.Monster,false,runLength:TimeSpan.Zero));
    }

    [Fact]
    public void CombatMatchLocksRosterAndRejectsConflictingReplays()
    {
        var end = DateTimeOffset.UtcNow;
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var clan = Guid.NewGuid();
        var roster = new Dictionary<Guid,Guid>{{a,clan},{b,Guid.NewGuid()}};
        var frag = new CompetitionManager.CombatCredit(Guid.NewGuid(),Guid.NewGuid(),
            CombatGame.OQuake,a,CombatMetric.Frag,end.AddSeconds(-1),Opponent:b);
        var other = frag with { Event=Guid.NewGuid(),Actor=b,Opponent=a };
        var match = new CompetitionManager.CombatMatch(frag.Match,frag.Game,end.AddMinutes(-1),
            end,roster,new[]{frag,other,frag});
        var snapshot = CompetitionManager.NormalizeMatch(a,match,end);
        Assert.Equal(2,snapshot.Credits.Length);
        var saved = CompetitionManager.SealMatch(new(),snapshot);
        var settings = new Dictionary<string,object>{{"entries",saved.Json}};
        var retry = CompetitionManager.NormalizeMatch(b,match with { Credits=new[]{other,frag} },end);
        Assert.Null(CompetitionManager.SealMatch(settings,retry).Json);
        roster[a] = Guid.NewGuid();
        Assert.Equal(clan,snapshot.Roster[a]);
        Assert.Throws<InvalidOperationException>(()=>CompetitionManager.SealMatch(settings,
            CompetitionManager.NormalizeMatch(a,match,end)));
        foreach(var invalid in new[]{frag with { At=end },frag with { Game=CombatGame.ODoom },
            frag with { Opponent=Guid.NewGuid() },other with { Event=frag.Event }})
            Assert.Throws<InvalidOperationException>(()=>CompetitionManager.NormalizeMatch(a,
                match with { Credits=new[]{frag,invalid} },end));
    }

    [Fact]
    public void RescueCupUsesSignedInRosterAndOneCreditPerDay()
    {
        var players=new List<TournamentParticipant>();
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var a=Guid.NewGuid(); var b=Guid.NewGuid();
        var win=new CompetitionManager.CombatCredit(Guid.NewGuid(),Guid.NewGuid(),CombatGame.OurWorld,
            a,CombatMetric.Rescue,start.AddHours(2));
        CompetitionManager.RescueCupCard Cup(Guid actor,string week=null,CompetitionManager.CombatCredit row=null)
            => CompetitionManager.ApplyCup(players,actor,start,row==null?start.AddHours(1):start.AddDays(3),week,row,out _);
        Assert.False(Cup(a,row:win).Joined);
        Assert.Contains("Join the Rescue Cup",Cup(a,row:win).CreditMessage);
        Assert.True(Cup(a,"20261220").Joined);
        Assert.Equal(1,Cup(a,"20261220").Players);
        Assert.Throws<InvalidOperationException>(()=>Cup(b,"20261213"));
        Assert.Equal(0,Cup(a,row:win with {At=start}).Score);
        Assert.Contains("play again",Cup(a,row:win with {At=start}).CreditMessage);
        Assert.Equal(1,Cup(a,row:win).Score);
        Assert.Contains("this rescue earned",Cup(a,row:win).CreditMessage);
        Assert.Contains("another rescue",Cup(a,row:win with {Match=Guid.NewGuid()}).CreditMessage);
        Assert.Equal(1,Cup(a,row:win with {Match=Guid.NewGuid()}).Score);
        Assert.Equal(2,Cup(a,row:win with {Match=Guid.NewGuid(),At=start.AddDays(1)}).Score);
        Cup(b,"20261220");
        Assert.Equal(0,Cup(b,row:win).Score);
        Assert.Equal(2,Cup(b,row:win with {Actor=b}).Rank);
        Assert.Equal(new[]{2,1},Cup(a).LeadingScores);
        Assert.Null(Cup(a).CreditMessage);
        Assert.Equal(new[]{0,1},Cup(a).ScoredDays);
        Assert.Equal(new[]{0},Cup(b).ScoredDays);
        Assert.Equal(new[]{0,3},Cup(b,row:win with {Actor=b,Match=Guid.NewGuid(),At=start.AddDays(3)}).ScoredDays);
        Assert.True(Cup(a).ScoredToday);
        Assert.False(CompetitionManager.ApplyCup(players,a,start,start.AddDays(2),null,null,out _).ScoredToday);
        var history=CompetitionManager.ApplyCup(players,a,start,start.AddDays(7),null,null,out var changed);
        Assert.False(changed);
        Assert.False(history.ScoredToday);
        Assert.Equal(1,history.Rank);
        Assert.Equal(new[]{0,1},history.ScoredDays);
        Assert.Equal(new[]{2,2},history.LeadingScores);
        var spectator=CompetitionManager.ApplyCup(players,Guid.NewGuid(),start,start.AddDays(7),null,null,out changed);
        Assert.False(changed);
        Assert.False(spectator.Joined);
        Assert.Empty(spectator.ScoredDays);
        Assert.Equal(2,players.Count);
    }

    [Fact]
    public void ShooterSprintHonoursWeeklyTeamAndEntryTimeWithoutRewritingTheMatch()
    {
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var actor=Guid.NewGuid(); var rival=Guid.NewGuid(); var id=Guid.NewGuid();
        var clan=Guid.NewGuid(); var other=Guid.NewGuid();
        var game=CombatGame.OQuake;
        CompetitionManager.CombatCredit Frag(int second)=>new(id,Guid.NewGuid(),game,
            actor,CombatMetric.Frag,start.AddSeconds(second),Opponent:rival);
        var match=new CompetitionManager.CombatMatch(id,game,start,start.AddMinutes(1),
            new(){{actor,clan},{rival,other}},new[]{Frag(1),Frag(5),Frag(20)});
        foreach(var entry in new[]{Guid.Empty,Guid.NewGuid(),clan})
        {
            var cup=new List<TournamentParticipant>();
            CompetitionManager.ApplyCup(cup,actor,start,start.AddSeconds(5),"20261220",null,out _,entry,"Stars");
            var saved=CompetitionManager.ApplySprint(new(),start,actor,match,cup);
            Assert.Equal(entry==Guid.Empty?"Solo":"Clan",saved.Value.WeeklyEntry);
            var scores=saved.Value.Standings.Where(x=>x.Game=="OQuake" && x.Metric=="Frag").ToArray();
            Assert.Equal(3,scores.Single(x=>!x.Clan).Best);
            Assert.Equal(entry==clan?2:0,scores.Single(x=>x.Clan).Best);
            Assert.Equal(entry==clan?1:0,scores.Single(x=>x.Clan).Competitors);
            Assert.Equal(clan,match.Roster[actor]);
            var store=new Dictionary<string,object>{{"entries",saved.Json}};
            Assert.Null(CompetitionManager.ApplySprint(store,start,actor,match,cup).Json);
        }
    }

    [Fact]
    public void WispSprintCountsOnlyPostEntryEventsAndKeepsIndividualScores()
    {
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var a=Guid.NewGuid(); var b=Guid.NewGuid(); var clan=Guid.NewGuid();
        var cup=new List<TournamentParticipant>();
        foreach(var player in new[]{a,b})
            CompetitionManager.ApplyCup(cup,player,start,start.AddSeconds(5),"20261220",null,out _,clan,"Stars");
        var id=Guid.NewGuid();
        CompetitionManager.CombatCredit Wisp(Guid owner,int second)=>new(id,Guid.NewGuid(),CombatGame.OurWorld,
            owner,CombatMetric.Monster,start.AddSeconds(second),"Shadow Wisp");
        var match=new CompetitionManager.CombatMatch(id,CombatGame.OurWorld,start,start.AddMinutes(1),
            new(){{a,Guid.Empty},{b,Guid.Empty}},new[]{Wisp(a,1),Wisp(a,5),Wisp(b,10)});
        var saved=CompetitionManager.ApplySprint(new(),start,a,match,cup);
        var board=saved.Value.Standings.Single(x=>x.Game=="OurWorld" && x.Clan);
        Assert.Equal(2,board.Best);
        Assert.Equal(1,board.Rank);
        Assert.Equal(2,saved.Value.Standings.Single(x=>x.Game=="Shared" && !x.Clan).Best);
        Assert.Equal(Guid.Empty,match.Roster[a]);
        var store=new Dictionary<string,object>{{"entries",saved.Json}};
        var stranger=CompetitionManager.ApplySprint(store,start,Guid.NewGuid(),null,cup).Value;
        Assert.Equal(0,stranger.Standings.Single(x=>x.Game=="Shared" && x.Clan).Rank);
        Assert.Null(CompetitionManager.ApplySprint(store,start,b,match,cup).Json);
    }

    [Fact]
    public void RescueCupFreezesClanAndCountsSharedMatchOnce()
    {
        var players=new List<TournamentParticipant>();
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var a=Guid.NewGuid(); var b=Guid.NewGuid(); var clan=Guid.NewGuid();
        CompetitionManager.RescueCupCard Join(Guid id,Guid team) =>
            CompetitionManager.ApplyCup(players,id,start,start,"20261220",null,out _,team,"Stars");
        Join(a,clan); Join(b,clan);
        Assert.Throws<InvalidOperationException>(()=>Join(a,Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(()=>Join(b,Guid.Empty));
        var win=new CompetitionManager.CombatCredit(Guid.NewGuid(),Guid.NewGuid(),CompetitionManager.CombatGame.OurWorld,
            a,CombatMetric.Rescue,start.AddHours(2));
        CompetitionManager.RescueCupCard Award(CompetitionManager.CombatCredit row) =>
            CompetitionManager.ApplyCup(players,row.Actor,start,start.AddDays(2),null,row,out _);
        Assert.Equal(1,Award(win).ClanScore);
        var same=Award(win with {Actor=b});
        Assert.Equal(1,same.ClanScore);
        Assert.Equal(1,same.Score);
        Assert.Equal("Stars",same.ClanName);
        var next=Award(win with {Match=Guid.NewGuid(),At=start.AddDays(1)});
        Assert.Equal(2,next.ClanScore);
        Assert.Equal(1,next.ClanRank);
        Assert.Equal(1,next.Clans);
        Assert.Equal(new[]{2},next.LeadingClanScores);
        Assert.Equal(new[]{1},same.LeadingClanScores);
        for(int i=0;i<12;i++)
        {
            var player=Guid.NewGuid();
            Join(player,Guid.NewGuid());
            Award(win with {Actor=player,Match=Guid.NewGuid()});
        }
        var visitor=Join(Guid.NewGuid(),Guid.Empty);
        Assert.Equal(13,visitor.Clans);
        Assert.Equal(new[]{2,1,1,1,1,1,1,1,1,1},visitor.LeadingClanScores);
        Assert.Null(visitor.ClanName);
        Assert.Equal(0,visitor.ClanRank);
    }

    [Fact]
    public void CombatScoresRespectWindowRosterGameAndReplay()
    {
        var a=Guid.NewGuid(); var b=Guid.NewGuid(); var c=Guid.NewGuid();
        var clan=Guid.NewGuid(); var match=Guid.NewGuid(); var now=DateTimeOffset.UtcNow;
        var roster=new Dictionary<Guid,Guid>{{a,clan},{b,clan},{c,Guid.NewGuid()}};
        var kill=new CompetitionManager.CombatCredit(match,Guid.NewGuid(),CombatGame.ODoom,
            a,CombatMetric.Monster,now,"imp");
        var rows=new[]{kill,kill,kill with {Game=CombatGame.OQuake,Species="ogre"},
            kill with {At=now.AddMinutes(1),Event=Guid.NewGuid()},
            kill with {Actor=Guid.NewGuid(),Event=Guid.NewGuid()}};
        var end=now.AddMinutes(1);
        Assert.Equal(2,CompetitionManager.CombatStandings(rows,roster,now,end,null,CombatMetric.Monster,false)[a]);
        Assert.Equal(1,CompetitionManager.CombatStandings(rows,roster,now,end,CombatGame.ODoom,CombatMetric.Monster,false,"imp")[a]);
        var frag=kill with {Metric=CombatMetric.Frag,Opponent=c};
        Assert.Equal(1,CompetitionManager.CombatStandings(new[]{frag,frag with {Opponent=b,Event=Guid.NewGuid()},
            frag with {Friendly=true,Event=Guid.NewGuid()}},roster,now,end,CombatGame.ODoom,CombatMetric.Frag,true)[clan]);
        Assert.Throws<ArgumentException>(()=>CompetitionManager.CombatStandings(rows,roster,now,end,null,CombatMetric.Frag,false));
        var win=kill with {Metric=CombatMetric.Rescue};
        Assert.Equal(2,CompetitionManager.CombatStandings(new[]{win,win with {Actor=b,Event=Guid.NewGuid()},
            win with {Game=CombatGame.OurWorld}},roster,now,end,null,CombatMetric.Rescue,true)[clan]);
    }

    [Fact]
    public void GameRepliesDistinguishEmptyBagsAndExpiredClocksFromMissingFields()
    {
        var options=new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var settings=new Newtonsoft.Json.JsonSerializerSettings {
            ContractResolver=new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver()
        };
        IEnumerable<Newtonsoft.Json.Linq.JObject> Payloads(object view)
        {
            yield return Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(view,settings));
            yield return Newtonsoft.Json.Linq.JObject.Parse(System.Text.Json.JsonSerializer.Serialize(view,options));
        }
        foreach(var page in Payloads(new CrossTimeView{Stage="Expired",RemainingSeconds=0}))
        {
            Assert.Equal(0,(int)page["remainingSeconds"]);
            Assert.False((bool)page["goldInBag"]);
            Assert.False((bool)page["silverInBag"]);
        }
        foreach(var team in Payloads(new ArenaView()))
        {
            Assert.Equal(0,(int)team["secondsRemaining"]);
            Assert.False((bool)team["celebrated"]);
        }
        var deadline=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        foreach(var card in Payloads(new CompetitionManager.EggEventCard{RegistrationClosesUtc=deadline,CanJoin=true}))
        {
            Assert.Equal(deadline,(DateTime)card["registrationClosesUtc"]);
            Assert.True((bool)card["canJoin"]);
            Assert.False((bool)card["full"]);
            Assert.False((bool)card["joined"]);
        }
    }

    [Fact]
    public void ArenaRankingRetryOnlyUpdatesMissingSeasonsAndSeparatesRewards()
    {
        var now=new DateTime(2026,12,26,18,0,0,DateTimeKind.Utc);
        var actor=Guid.NewGuid();
        var session=Guid.NewGuid();
        var ledger=KarmaManager.DuelReward(new Dictionary<string,object>(),actor,session,now,now,out _);
        Assert.Equal(session.ToString("D"),ledger["ourWorldDuelBoardMatch"]);
        var boards=new[]{SeasonType.Daily,SeasonType.Weekly,SeasonType.Monthly,SeasonType.Quarterly,SeasonType.Yearly}
            .Select(season=>new LeaderboardEntry{AvatarId=actor,SeasonType=season}).ToArray();
        foreach(var entry in boards.Take(3)) Assert.True(CompetitionManager.MarkArenaScore(entry,true,now));
        var restored=Newtonsoft.Json.JsonConvert.DeserializeObject<LeaderboardEntry[]>(
            Newtonsoft.Json.JsonConvert.SerializeObject(boards));
        Assert.Equal(2,restored.Count(e=>CompetitionManager.MarkArenaScore(e,true,now)));
        Assert.Equal(0,restored.Count(e=>CompetitionManager.MarkArenaScore(e,true,now)));
        Assert.Equal(5,restored.Count(e=>CompetitionManager.MarkArenaScore(e,false,now)));
        Assert.True(CompetitionManager.MarkArenaScore(restored.Last(),true,now.AddDays(1)));
        Assert.False(CompetitionManager.MarkArenaScore(restored.Last(),true,now));
    }

    [Fact]
    public void OutdoorBoardRepairsPartialWritesWithoutReplayingLegacyOrOtherSeasons()
    {
        var actor=Guid.NewGuid();
        var manager=new CompetitionManager(null,null,new ProviderManager(null,null));
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        KarmaTransaction Credit(DateTime at,bool tracked=true)=>new() {Id=Guid.NewGuid(),AvatarId=actor,
            Timestamp=at,Amount=10,SourceType=KarmaSourceType.Game,OutdoorBoardCredit=tracked};
        var history=new List<KarmaTransaction>{Credit(now,false),Credit(now.AddMonths(-1)),Credit(now)};
        var saved=KarmaManager.BuildDurableKarmaSettings(new(),30,history,history.Last());
        history=KarmaManager.ParseDurableKarmaState(actor,new(){Result=saved}).Result.Transactions;
        var entries=new List<LeaderboardEntry>();
        bool Apply()=>manager.ApplyOutdoorScore(entries,actor,SeasonType.Monthly,now,history);
        Assert.True(Apply());
        Assert.Equal(10,entries.Single().Score);
        entries=Newtonsoft.Json.JsonConvert.DeserializeObject<List<LeaderboardEntry>>(
            Newtonsoft.Json.JsonConvert.SerializeObject(entries));
        Assert.False(Apply());
        history.Add(Credit(now.AddMinutes(2)));
        Assert.True(Apply());
        Assert.Equal(20,entries.Single().Score);
        Assert.False(Apply());
        entries.Clear();
        history.Add(Credit(now.AddDays(1)));
        Assert.True(Apply());
        Assert.Equal(30,entries.Single().Score);
        Assert.Equal(10,entries.Single().GainToday);
        Assert.Equal(now.AddDays(1).Date,entries.Single().GainDay);
        entries.Clear(); // Another board missed both writes.
        Assert.True(manager.ApplyOutdoorScore(entries,actor,SeasonType.Daily,now,history));
        Assert.Equal(20,entries.Single().Score);
        Assert.False(manager.ApplyOutdoorScore(entries,actor,SeasonType.Daily,now,history.Take(3).ToList()));
    }

    [Fact]
    public void ArenaRetriesRespectLegacyMarkersAndSeasonBoundaries()
    {
        var now=new DateTime(2026,12,1,0,0,0,DateTimeKind.Utc);
        var legacy=new LeaderboardEntry{SeasonType=SeasonType.Yearly};
        legacy.Metadata["arenaTitanDay"]="20261201";
        Assert.False(CompetitionManager.MarkArenaScore(legacy,false,now.AddSeconds(-1)));
        Assert.False(CompetitionManager.MarkArenaScore(legacy,false,now));
        foreach(var season in new[]{SeasonType.Daily,SeasonType.Monthly})
        {
            var entry=new LeaderboardEntry{SeasonType=season,SeasonStart=now};
            Assert.True(CompetitionManager.MarkArenaScore(entry,true,now));
            Assert.False(CompetitionManager.MarkArenaScore(entry,true,now.AddSeconds(-1)));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MidnightArenaRetriesCreditBothDaysOnceWithoutRewindingToday(bool duel)
    {
        var now=new DateTime(2026,12,26,0,0,2,DateTimeKind.Utc);
        var yesterday=now.AddSeconds(-4);
        var actor=Guid.NewGuid();
        var manager=new CompetitionManager(null,null,new ProviderManager(null,null));
        var entries=new List<LeaderboardEntry>();
        bool Award(DateTime at)=>manager.ApplyArenaScore(entries,actor,SeasonType.Monthly,duel,at);
        Assert.True(Award(now));
        var stamp=entries.Single().LastUpdated;
        entries=Newtonsoft.Json.JsonConvert.DeserializeObject<List<LeaderboardEntry>>(
            Newtonsoft.Json.JsonConvert.SerializeObject(entries));
        Assert.True(Award(yesterday));
        Assert.False(Award(yesterday));
        Assert.False(Award(now));
        Assert.False(Award(yesterday.AddDays(-1)));
        var entry=entries.Single();
        Assert.Equal(duel?20:2000,entry.Score);
        Assert.Equal(duel?10:1000,entry.GainToday);
        Assert.Equal(now.Date,entry.GainDay);
        Assert.Equal(stamp,entry.LastUpdated);
    }

    [Fact]
    public void OlderWalkingRewardsStillWarmEachEligibleNestOnce()
    {
        var actor=Guid.NewGuid();
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var history=Enumerable.Range(0,120).Select(i=>new KarmaTransaction {
            Id=Guid.NewGuid(),AvatarId=actor,SourceType=KarmaSourceType.Game,
            Timestamp=now.AddMinutes(-i),Amount=10,Description=i>=115?"Walking reward":"Other"
        }).ToList();
        history.Add(history.Last());
        history.Add(new KarmaTransaction{AvatarId=actor,SourceType=KarmaSourceType.Game,Timestamp=now.AddDays(-1)});
        var activity=PetNest.ActivityToday(actor,now,history);
        Assert.Equal(121,activity.Count);
        Assert.Equal(now.AddMinutes(-119),activity.First().Timestamp);
        var nest=new PetNest{ReadyUtc=now.AddHours(1)};
        for(int i=0;i<2;i++) nest.ApplyActivity(actor,now.AddHours(-3),now,activity);
        Assert.Equal(1,nest.BonusMinutes);
        Assert.Equal(0,nest.WalkingRemainder);
        var recent=new PetNest{StartedUtc=now.AddMinutes(-30),ReadyUtc=now.AddHours(1)};
        recent.ApplyActivity(actor,now.AddHours(-3),now,activity);
        Assert.Equal(0,recent.BonusMinutes);
        Assert.Equal(0,recent.WalkingRemainder);
    }

    [Fact]
    public async System.Threading.Tasks.Task ArenaCupCanScoreAfterDailyKarmaBeforeJoining()
    {
        var roster=new List<TournamentParticipant>();
        var start=new DateTime(2026,12,20,0,0,0,DateTimeKind.Utc);
        var player=Guid.NewGuid();
        var first=new CompetitionManager.CombatCredit(Guid.NewGuid(),Guid.NewGuid(),CombatGame.OurWorld,
            player,CombatMetric.Rescue,start.AddHours(1));
        CompetitionManager.ApplyCup(roster,player,start,start.AddHours(2),"20261220",null,out _);
        var second=first with {Match=Guid.NewGuid(),Event=Guid.NewGuid(),At=start.AddHours(3)};
        int writes=0;
        foreach(var credit in new[]{first,second,second,second with {Match=Guid.NewGuid()}})
        {
            Assert.True(await KarmaManager.PublishArenaScoresAsync(false,
                _=>throw new InvalidOperationException("Do not repeat the daily award"),()=>{
                    var card=CompetitionManager.ApplyCup(roster,player,start,start.AddHours(4),null,credit,out var changed);
                    if(changed) writes++;
                    Assert.Equal(credit==first?0:1,card.Score);
                    return System.Threading.Tasks.Task.FromResult(true);
                },publishBoards:false));
        }
        Assert.Equal(1,writes);
    }

    [Fact]
    public async System.Threading.Tasks.Task ArenaRetriesOnlyFailedRankingsAndReportsPersistentFailures()
    {
        var attempts=new List<SeasonType>();
        int cups=0;
        Assert.True(await KarmaManager.PublishArenaScoresAsync(false,season=>{
            attempts.Add(season);
            return System.Threading.Tasks.Task.FromResult(season!=SeasonType.Monthly || attempts.Count>5);
        },()=>System.Threading.Tasks.Task.FromResult(++cups==2)));
        Assert.Equal(6,attempts.Count);
        Assert.Equal(5,attempts.Distinct().Count());
        Assert.Equal(SeasonType.Monthly,attempts.Last());
        Assert.Equal(2,cups);
        attempts.Clear();
        Assert.False(await KarmaManager.PublishArenaScoresAsync(true,season=>{
            attempts.Add(season);
            return System.Threading.Tasks.Task.FromResult(false);
        },()=>throw new InvalidOperationException()));
        Assert.Equal(10,attempts.Count);
    }

    [Fact]
    public void FriendlyDuelRewardsBothPlayersOnceAcrossRetriesAndRematches()
    {
        var now=new DateTime(2026,12,26,11,0,0,DateTimeKind.Utc);
        var match=new HarmonyArenaManager.Match{Mode="Duel",Begun=true};
        foreach(var element in new[]{"Fire","Water"})
            match.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),Elements=new[]{element}});
        Assert.False(HarmonyArenaManager.FriendlyFinish(match));
        while(!match.Finished && match.Round<40) HarmonyArenaManager.Move(match,match.Turn,"Pulse");
        match.CompletedUtc=now;
        Assert.True(HarmonyArenaManager.FriendlyFinish(match));
        var session=Guid.NewGuid();
        foreach(var player in match.Players)
        {
            var actor=player.Owner;
            var saved=KarmaManager.DuelReward(new Dictionary<string,object>(),actor,session,now,now,out _);
            Assert.Equal(10,Convert.ToInt64(saved["totalKarma"]));
            Assert.Null(KarmaManager.DuelReward(saved,actor,session,now,now,out var retry));
            Assert.Contains("+10 Karma",retry);
            Assert.Null(KarmaManager.DuelReward(saved,actor,Guid.NewGuid(),now,now,out var capped));
            Assert.Contains("already",capped);
            var titan=KarmaManager.TitanReward(saved,actor,Guid.NewGuid(),now,now,out _);
            Assert.Equal(1010,Convert.ToInt64(titan["totalKarma"]));
            Assert.Null(KarmaManager.DuelReward(titan,actor,session,now,now.AddDays(1),out _));
            var tomorrow=KarmaManager.DuelReward(titan,actor,Guid.NewGuid(),now.AddDays(1),now.AddDays(1),out _);
            Assert.Equal(1020,Convert.ToInt64(tomorrow["totalKarma"]));
        }
        match.Abandoned=true;
        Assert.False(HarmonyArenaManager.FriendlyFinish(match));
        match.Abandoned=false;
        match.Mode="Practice";
        Assert.False(HarmonyArenaManager.FriendlyFinish(match));
    }

    [Fact]
    public void PublicEggViewsKeepStandingsButLeaveIdentityAndReceiptsPrivate()
    {
        var actor=Guid.NewGuid();
        var row=new LeaderboardEntry { AvatarId=actor,AvatarName="PrivateName",AvatarUsername="PrivateLogin",
            Rank=7,Score=123,SeasonType=SeasonType.Weekly,GainToday=90 };
        row.Metadata["receipt"]=actor;
        row.Stats["actor"]=actor;
        var game=new Tournament { CreatedBy=actor,CurrentParticipants=1,Name="Spring" };
        game.Participants.Add(new TournamentParticipant { AvatarId=actor });
        game.Metadata["receipt"]=actor;
        var score=CompetitionManager.PublicEggScore(row);
        var listing=CompetitionManager.PublicEggEvent(game);
        var serialized=Newtonsoft.Json.JsonConvert.SerializeObject(new {score,listing});
        Assert.DoesNotContain(actor.ToString(),serialized);
        Assert.DoesNotContain("Private",serialized);
        Assert.DoesNotContain(row.Id.ToString(),serialized);
        Assert.Equal(7,score.Rank);
        Assert.Equal(123,score.Score);
        Assert.Equal(0,score.GainToday);
        Assert.Equal(game.Id,listing.Id);
        Assert.Equal(1,listing.CurrentParticipants);
        Assert.Empty(listing.Participants);
        Assert.Single(game.Participants);
        Assert.Equal(actor,row.AvatarId);
        Assert.Single(row.Metadata);
    }

    [Fact]
    public void ConcurrentCelebrationsKeepBothReceiptsAndNeverReplayAnAward()
    {
        var now=new DateTime(2026,12,26,23,59,59,DateTimeKind.Utc);
        var host=Guid.NewGuid();
        var guest=Guid.NewGuid();
        var first=Guid.NewGuid();
        var second=Guid.NewGuid();
        var awarded=new HarmonyArenaManager.Match {Mode="Rescue",Finished=true,CompletedUtc=now,Revision=12};
        awarded.Players.Add(new HarmonyArenaManager.Side{Owner=host,Pets=new[]{Guid.NewGuid()},Elements=new[]{"Fire"}});
        awarded.Players.Add(new HarmonyArenaManager.Side{Owner=guest,Pets=new[]{Guid.NewGuid()},Elements=new[]{"Air"}});
        var latest=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(
            Newtonsoft.Json.JsonConvert.SerializeObject(awarded));
        latest.Celebrated.Add(host);
        latest.RewardMessages[host]="host XP";
        latest.Receipts[first]="host action";
        awarded.Celebrated.Add(guest);
        awarded.RewardMessages[guest]="guest XP";
        awarded.Receipts[second]="guest action";
        var row=new STARNETHolon(HolonType.GameSession){Id=Guid.NewGuid(),MetaData=new Dictionary<string,object>{
            {OwnedRecordTypes.EntityTypeKey,OwnedRecordTypes.HarmonyArena},
            {HarmonyArenaManager.Key,Newtonsoft.Json.JsonConvert.SerializeObject(latest)}}};
        var merged=HarmonyArenaManager.MergeCelebration(row,awarded,guest,second,now);
        Assert.False(merged.IsError);
        Assert.Same(row,merged.Result.Save);
        var match=merged.Result.Value;
        Assert.Equal(13,match.Revision);
        Assert.Equal("host XP",match.RewardMessages[host]);
        Assert.Equal("guest XP",match.RewardMessages[guest]);
        Assert.Equal(2,match.Receipts.Count);
        Assert.Empty(HarmonyArenaManager.Choices(match,0,now));
        Assert.Empty(HarmonyArenaManager.Choices(match,1,now));
        var replay=HarmonyArenaManager.MergeCelebration(row,awarded,guest,second,now);
        Assert.Null(replay.Result.Save);
        Assert.Equal(13,replay.Result.Value.Revision);
        awarded.Receipts[second]="different action";
        Assert.True(HarmonyArenaManager.MergeCelebration(row,awarded,guest,second,now).IsError);
        awarded.Receipts[second]="guest action";
        awarded.Players[1].Owner=Guid.NewGuid();
        Assert.True(HarmonyArenaManager.MergeCelebration(row,awarded,guest,second,now).IsError);
    }

    [Fact]
    public void ArenaClockStopsWithMovesAndDoesNotExtendAResumedMatch()
    {
        var start=new DateTime(2026,12,26,23,50,0,DateTimeKind.Utc);
        var match=new HarmonyArenaManager.Match {Mode="Rescue",Until=start.AddMinutes(30)};
        match.Players.Add(new HarmonyArenaManager.Side());
        Assert.Equal(1800,HarmonyArenaManager.SecondsRemaining(match,start));
        Assert.Equal(600,HarmonyArenaManager.SecondsRemaining(match,start.AddMinutes(20)));
        Assert.Equal(1,HarmonyArenaManager.SecondsRemaining(match,match.Until.AddTicks(-1)));
        Assert.Contains("Begin",HarmonyArenaManager.Choices(match,0,match.Until.AddTicks(-1)));
        Assert.Equal(0,HarmonyArenaManager.SecondsRemaining(match,match.Until));
        Assert.Empty(HarmonyArenaManager.Choices(match,0,match.Until));
        match.Finished=true;
        Assert.Equal(0,HarmonyArenaManager.SecondsRemaining(match,start.AddMinutes(1)));
        match.CompletedUtc=start;
        var midnight=start.Date.AddDays(1);
        Assert.Equal(600,HarmonyArenaManager.CelebrationSecondsRemaining(match,0,start));
        Assert.Equal(1,HarmonyArenaManager.CelebrationSecondsRemaining(match,0,midnight.AddTicks(-1)));
        Assert.Equal(0,HarmonyArenaManager.CelebrationSecondsRemaining(match,0,midnight));
        match.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid()});
        match.Celebrated.Add(match.Players[0].Owner);
        Assert.Equal(0,HarmonyArenaManager.CelebrationSecondsRemaining(match,0,start));
        Assert.Equal(600,HarmonyArenaManager.CelebrationSecondsRemaining(match,1,start));
        match.Abandoned=true;
        Assert.Equal(0,HarmonyArenaManager.CelebrationSecondsRemaining(match,1,start));
    }

    [Fact]
    public void JourneyIsManagerOwnedWithoutRestrictingOtherCustomSaves()
    {
        var row=new STARNETHolon(HolonType.Custom){Id=Guid.NewGuid(),CustomHolonType="StoryDraft"};
        SystemHolonWrites.Demand(row);
        row.CustomHolonType=JourneyManager.Kind;
        Assert.Throws<SystemHolonWriteDeniedException>(()=>SystemHolonWrites.Demand(row));
        using(SystemHolonWrites.Enter()) SystemHolonWrites.Demand(row);
        row.CustomHolonType=" "+JourneyManager.Kind.ToUpperInvariant()+" ";
        Assert.Throws<SystemHolonWriteDeniedException>(()=>SystemHolonWrites.Demand(row));
    }

    [Fact]
    public void GuideCanResumeAProtectedKeeperPortalWithoutReplayingTheFlood()
    {
        var keeper=Guid.NewGuid();
        var guide=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var portal=new STARNETHolon(HolonType.Portal){Id=Guid.NewGuid(),CreatedByAvatarId=keeper,
            ParentHolonId=keeper,MetaData=new Dictionary<string,object>()};
        var gate=new CrossTimeManager.Gate();
        CrossTimeCommand Command(string action)=>new CrossTimeCommand{Action=action,SessionId=portal.Id,
            OperationId=Guid.NewGuid(),Revision=gate.Revision};
        void Reload()
        {
            portal.MetaData[CrossTimeManager.Key]=Newtonsoft.Json.JsonConvert.SerializeObject(gate);
            Assert.Throws<SystemHolonWriteDeniedException>(()=>SystemHolonWrites.Demand(portal));
            gate=CrossTimeManager.ReadGate(portal,portal.Id);
            Assert.NotNull(gate);
        }
        CrossTimeManager.Apply(gate,keeper,Command("Sanctuary"),null,now);
        Reload();
        CrossTimeManager.Apply(gate,guide,Command("Join"),null,now);
        Reload();
        CrossTimeManager.Apply(gate,keeper,Command("Align"),null,now);
        var turn=Command("Divert");
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,keeper,turn,null,now));
        CrossTimeManager.Apply(gate,guide,turn,null,now);
        Reload();
        int revision=gate.Revision;
        CrossTimeManager.Apply(gate,guide,turn,null,now);
        Assert.Equal(revision,gate.Revision);
        Assert.Equal("Shield",gate.Stage);
        Assert.Equal(keeper,gate.Keeper);
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,Guid.NewGuid(),turn,null,now));
        Assert.Null(CrossTimeManager.ReadGate(portal,Guid.NewGuid()));
        portal.ParentHolonId=guide;
        Assert.Null(CrossTimeManager.ReadGate(portal,portal.Id));
        portal.CreatedByAvatarId=guide;
        Assert.Null(CrossTimeManager.ReadGate(portal,portal.Id));
    }

    [Fact]
    public void TitanMapReceiptRequiresTheSameDayAndRequestedPlace()
    {
        var today=new DateTime(2026,12,26,23,59,59,DateTimeKind.Utc);
        var data=new Dictionary<string,object>{{"ourWorldTitanDay","2026-12-26"},{"ourWorldTitanSite","park"}};
        Assert.Equal("park",KarmaManager.SavedTitan(data,new[]{"garden","park"},today));
        Assert.Null(KarmaManager.SavedTitan(data,new[]{"garden","Park"},today));
        Assert.Null(KarmaManager.SavedTitan(data,new[]{"park"},today.AddSeconds(1)));
        data.Remove("ourWorldTitanSite");
        Assert.Null(KarmaManager.SavedTitan(data,new[]{"park"},today));
    }

    [Fact]
    public void FestivalLooksFollowTeamOrderAcrossAnOrdinarySlot()
    {
        var eggs=new[]{"Easter","Christmas",null}.Select(name=>new Egg {
            Nest=new PetNest {Festival=name}, HatchedPets={new Pet {Id=Guid.NewGuid()}}
        }).ToArray();
        var team=new[]{1,2,0}.Select(i=>eggs[i].HatchedPets[0].Id).ToArray();
        Assert.Equal(new[]{"Christmas","","Easter"},HarmonyArenaManager.TeamFestivals(eggs,team));
    }

    [Fact]
    public void ArenaRejectsAmbiguousPetsWithoutBlockingOtherCompanions()
    {
        var actor=Guid.NewGuid();
        var a=new Pet {Id=Guid.NewGuid(),Element="Fire"};
        var b=new Pet {Id=Guid.NewGuid(),Element="Water"};
        var duplicate=new Pet {Id=a.Id,Element="Earth"};
        var eggs=new Egg[] {null,
            new Egg {IsHatched=true,Nest=new PetNest {Festival="Easter"},HatchedPets={duplicate}},
            new Egg {IsHatched=true,Nest=new PetNest(),HatchedPets={null,a,b}}};
        Assert.Null(HarmonyArenaManager.SelectTeam(actor,new[]{a.Id},eggs));
        Assert.Null(HarmonyArenaManager.SelectTeam(actor,new[]{a.Id,b.Id},eggs));
        duplicate.Element=null;
        Assert.Null(HarmonyArenaManager.SelectTeam(actor,new[]{a.Id},eggs));
        var team=HarmonyArenaManager.SelectTeam(actor,new[]{b.Id},eggs);
        Assert.Equal(new[]{"Water"},team.Elements);
        Assert.Equal(new[]{""},team.Festivals);
    }

    [Fact]
    public void BothRolesShareGateDeadlineAndBuriedPlansStayAvailable()
    {
        var now=DateTime.UtcNow;
        var gate=new CrossTimeManager.Gate{Keeper=Guid.NewGuid(),Guide=Guid.NewGuid(),Until=now.AddMinutes(20)};
        var read=new CrossTimeCommand{Action="Read",SessionId=Guid.NewGuid()};
        CrossTimeView View(Guid actor,DateTime at)=>CrossTimeManager.Apply(gate,actor,read,null,at);
        Assert.Equal(1200,View(gate.Keeper,now).RemainingSeconds);
        Assert.Equal(1,View(gate.Guide,gate.Until.AddMilliseconds(-1)).RemainingSeconds);
        Assert.Equal(0,View(gate.Guide,gate.Until).RemainingSeconds);
        Assert.Equal("Expired",View(gate.Keeper,gate.Until).Stage);
        gate.Stage="Buried";
        var later=View(gate.Keeper,gate.Until.AddDays(1));
        Assert.Null(later.RemainingSeconds);
        Assert.Contains("Unearth",later.Actions);
        gate.Stage="Bloom";
        Assert.Null(View(gate.Guide,gate.Until).RemainingSeconds);
    }

    [Fact]
    public void SwitchingCompanionsChecksTheOriginalFollowerBeforeReplacingIt()
    {
        var walker=new Pet{Id=Guid.NewGuid(),IsActive=true,Progress=new PetProgress{Revision=3}};
        var other=new Pet{Id=Guid.NewGuid()};
        var pets=new[]{walker,other};
        var choice=walker.Id.ToString("N")+":3";
        Assert.True(PetProgress.MatchesFollower(pets,choice));
        Assert.True(PetProgress.MatchesFollower(pets,""));
        Assert.False(PetProgress.MatchesFollower(pets,"none"));
        walker.Progress.Revision++;
        Assert.False(PetProgress.MatchesFollower(pets,choice));
        walker.IsActive=false;
        Assert.True(PetProgress.MatchesFollower(pets,"none"));
        other.IsActive=true;
        Assert.False(PetProgress.MatchesFollower(pets,choice));
        Assert.False(PetProgress.MatchesFollower(pets,"none"));
        Assert.True(PetProgress.MatchesFollower(pets,other.Id.ToString("N")+":0"));
    }

    [Fact]
    public void BusyDayDoesNotHideWalkingHeartBehindOtherRewards()
    {
        var actor=Guid.NewGuid();
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var pet=new Pet{IsActive=true,Progress=new PetProgress{FollowingSinceUtc=now.AddHours(-2)}};
        var history=Enumerable.Range(1,120).Select(i=>new KarmaTransaction{
            Id=Guid.NewGuid(), AvatarId=actor, Timestamp=now.AddSeconds(-i), Amount=10,
            SourceType=KarmaSourceType.Game, PositiveActivity="Generic"}).ToList();
        history.Last().PositiveActivity="Walking100Steps";
        var saved=KarmaManager.BuildDurableKarmaSettings(new(),1200,history,history.First());
        var ledger=KarmaManager.ParseDurableKarmaState(actor,new(){Result=saved});
        Assert.False(ledger.IsError);
        Assert.False(PetProgress.WalkTogether(actor,pet,now,ledger.Result.Transactions.OrderByDescending(r=>r.Timestamp).Take(100)));
        Assert.True(PetProgress.WalkTogether(actor,pet,now,ledger.Result.Transactions));
        Assert.False(PetProgress.WalkTogether(actor,pet,now,ledger.Result.Transactions));
        Assert.Equal(1,pet.Progress.Friendship);
    }

    [Fact]
    public void WalkingHeartNeedsAnOwnedRewardAfterFollowingAndOnlyCountsOnce()
    {
        var actor=Guid.NewGuid();
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var pet=new Pet{IsActive=true,Progress=new PetProgress{FollowingSinceUtc=now.AddMinutes(-3)}};
        var reward=new KarmaTransaction{Id=Guid.NewGuid(),AvatarId=actor,Timestamp=now.AddMinutes(-4),
            SourceType=KarmaSourceType.Game,Description="Walking reward",Amount=10};
        bool Claim()=>PetProgress.WalkTogether(actor,pet,now,new[]{reward,reward});
        Assert.False(Claim());
        reward.Timestamp=now.AddMinutes(-1);
        Assert.False(Claim()); // A title and amount alone are not a walking receipt.
        reward.PositiveActivity="Generic";
        Assert.False(Claim());
        reward.PositiveActivity="Walking100Steps";
        reward.Description="Localized walking title";
        var settings=KarmaManager.BuildDurableKarmaSettings(new(),10,new(){reward},reward);
        var ledger=KarmaManager.ParseDurableKarmaState(actor,new(){Result=settings});
        Assert.False(ledger.IsError);
        reward=Assert.Single(ledger.Result.Transactions);
        Assert.True(reward.IsWalkingReward);
        reward.AvatarId=Guid.NewGuid();
        Assert.False(Claim());
        reward.AvatarId=actor;
        pet.IsActive=false;
        Assert.False(Claim());
        pet.IsActive=true;
        Assert.True(Claim());
        Assert.False(Claim());
        now=now.AddDays(1);
        Assert.False(Claim());
        reward.Id=Guid.NewGuid();
        reward.Timestamp=now;
        Assert.True(Claim());
        Assert.Equal(2,pet.Progress.Friendship);
    }

    [Fact]
    public void ArenaRejectsOrdinaryGameRecordsAndProtectsMatchWrites()
    {
        var record=new STARNETHolon(HolonType.GameSession){Id=Guid.NewGuid(),
            MetaData=new Dictionary<string,object>{{"ourworld.harmony.v1","{}"}}};
        Assert.False(HarmonyArenaManager.IsArena(record));
        record.MetaData[OwnedRecordTypes.EntityTypeKey]=OwnedRecordTypes.HarmonyArena;
        Assert.True(HarmonyArenaManager.IsArena(record));
        Assert.Throws<SystemHolonWriteDeniedException>(()=>SystemHolonWrites.Demand(record));
        using(SystemHolonWrites.Enter()) SystemHolonWrites.Demand(record);
        Assert.Throws<SystemHolonWriteDeniedException>(()=>SystemHolonWrites.Demand(record));
    }

    [Fact]
    public void TitanRewardSurvivesLostReceiptAndPreservesSoloProgress()
    {
        var owner=Guid.NewGuid();
        var session=Guid.NewGuid();
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var prior=new Dictionary<string,object>{{"ourWorldLightStage",2}};
        var first=KarmaManager.TitanReward(prior,owner,session,now,now,out var receipt);
        Assert.Null(receipt);
        Assert.Equal(1000L,first["totalKarma"]);
        Assert.Equal(1,first["karmaTransactions"]);
        Assert.Equal(2,first["ourWorldLightStage"]);
        Assert.Null(KarmaManager.TitanReward(first,owner,session,now,now.AddMinutes(1),out receipt));
        Assert.Contains("+1,000",receipt);
        Assert.Null(KarmaManager.TitanReward(first,owner,Guid.NewGuid(),now,now,out receipt));
        Assert.Contains("already",receipt);
        var tomorrow=now.AddDays(1);
        Assert.Null(KarmaManager.TitanReward(first,owner,session,now,tomorrow,out receipt));
        Assert.Null(receipt);
        var second=KarmaManager.TitanReward(first,owner,Guid.NewGuid(),tomorrow,tomorrow,out receipt);
        Assert.Equal(2000L,second["totalKarma"]);
        Assert.Equal(2,second["karmaTransactions"]);
    }

    [Fact]
    public void RescueHealerAndDefenderBonusesRequireFriends()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Until=now.AddMinutes(5),Energy=60};
        m.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),Pets=new Guid[1],Elements=new[]{"Fire"}});
        Assert.DoesNotContain("Healer",HarmonyArenaManager.Choices(m,0,now));
        m.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),Pets=new Guid[1],Elements=new[]{"Earth"}});
        HarmonyArenaManager.Move(m,1,"Healer");
        HarmonyArenaManager.Move(m,0,"Begin");
        HarmonyArenaManager.Move(m,0,"Guard");
        Assert.Equal(90,m.Target);
        Assert.Equal(13,HarmonyArenaManager.HealGain(m,1)); // 5 base and the advertised +8 Healer bonus
        HarmonyArenaManager.Move(m,1,"Heal");
        Assert.Equal(73,m.Energy);
        m.Mode="Duel";
        HarmonyArenaManager.Move(m,0,"Guard");
        Assert.Equal(85,m.Target);
    }

    [Fact]
    public void RescueRolesLockAtStartAndBoostOnlyOneFriendHit()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Until=now.AddMinutes(5)};
        for(int i=0;i<2;i++)
            m.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),Pets=new Guid[1],Elements=new[]{"Fire"}});
        void Play(int i,string action)
        {
            Assert.Contains(action,HarmonyArenaManager.Choices(m,i,now));
            HarmonyArenaManager.Move(m,i,action);
        }
        Play(1,"Attacker");
        Play(0,"Supporter");
        Assert.Equal(0,m.Round);
        Play(0,"Begin");
        Assert.DoesNotContain("Healer",HarmonyArenaManager.Choices(m,0,now));
        Play(0,"Guard");
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Play(1,"Pulse");
        Assert.Equal(62,m.Target);
        Assert.Null(m.AssistedBy);
        Play(0,"Heal");
        Play(1,"Pulse");
        Assert.Equal(39,m.Target);
    }

    [Fact]
    public void ShadowTitanNeedsTwoDifferentCastersAndSurvivesReload()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Until=now.AddMinutes(10)};
        string[] Options(int i)=>HarmonyArenaManager.Choices(m,i,now).ToArray();
        void Turn(int i,string skill)
        {
            Assert.Contains(skill,Options(i));
            HarmonyArenaManager.Move(m,i,skill);
        }
        m.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),Pets=new Guid[1],Elements=new[]{"Water"}});
        Assert.DoesNotContain("Light Boss",Options(0));
        m.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid(),Pets=new Guid[1],Elements=new[]{"Fire"}});
        Assert.DoesNotContain("Light Boss",Options(1));
        Turn(0,"Light Boss");
        Assert.DoesNotContain("Pulse",Options(0));
        Assert.DoesNotContain("Love & Light",Options(1));
        for(int i=0;i<4;i++) { Turn(0,"Love & Light"); Turn(1,"Guard"); }
        Turn(0,"Love & Light");
        Assert.Equal(1,m.Target);
        Assert.False(m.Finished);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.Single(m.LightCasters);
        Turn(1,"Love & Light");
        Assert.True(m.Finished);
        Assert.Equal(0,m.Target);
        m.CompletedUtc=now;
        Assert.Contains("Celebrate",Options(0));
        Assert.Contains("Celebrate",Options(1));
        m.Celebrated.Add(m.Players[0].Owner);
        Assert.Empty(Options(0));
        m.Target=1;
        Assert.Empty(Options(1));
    }

    static IHolon Ledger(Guid owner,long value)
    {
        var id=(Guid)typeof(HolonManager).GetMethod("GetSettingsHolonId",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,new object[]{owner,"karma"});
        var row=(IHolon)typeof(HolonManager).GetMethod("CreateSettingsHolon",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,new object[]{id,owner,"karma"});
        row.MetaData["totalKarma"]=value;
        return row;
    }

    [Fact]
    public void OnlyVerifiedCurrentAvatarsContribute()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),c=Guid.NewGuid();
        var missing=new HashSet<Guid>{a,b,c};
        var bad=Ledger(c,5000);
        bad.Id=Guid.NewGuid();
        Assert.Equal(85L,HolonManager.SumPlanetLight(new[]{Ledger(a,100),Ledger(b,-15),Ledger(Guid.NewGuid(),25),bad},missing));
        Assert.Equal(c,Assert.Single(missing));
    }

    [Fact]
    public void RepeatedLedgersCannotInflatePlanetLight()
    {
        var id=Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(()=>HolonManager.SumPlanetLight(new[]{Ledger(id,10),Ledger(id,10)},new HashSet<Guid>{id}));
    }

    [Fact]
    public void GuideMatchesEveryHatch()
    {
        var all=CompanionGuide.EditionOne();
        Assert.True(CompanionGuide.Complete(all));
        foreach(var row in all)
        {
            var pet=PetSpecies.Resolve(row.Element,row.Species!="Dragon");
            Assert.Equal(row.Id,pet.Id);
            Assert.Equal(row.Ability,pet.Ability);
            Assert.Equal(row.DefinitionVersion,pet.DefinitionVersion);
        }
        Assert.Equal("Dragon",PetSpecies.Resolve("Rainbow",true).Species);
    }

    [Fact]
    public void TitanLightFollowsEachCastersOwnVisitAndNeverDoubleCounts()
    {
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var session=Guid.NewGuid();
        var ids=Enumerable.Range(0,4).Select(_=>Guid.NewGuid()).ToArray();
        var rows=ids.Select(id=>Ledger(id,0)).ToArray();
        for(int i=0;i<4;i++)
        {
            var visit=new PlaceVisitRecord{Id=Guid.NewGuid(),Category="Park",PlaceId=i==3?"hill":"lake",VisitedUtc=now};
            var prior=new Dictionary<string,object>{{"placeVisits.v1",Newtonsoft.Json.JsonConvert.SerializeObject(new[]{visit})}};
            var reward=KarmaManager.TitanReward(prior,ids[i],session,now,now,out _,visit.Id);
            Assert.Equal(visit.PlaceId,reward["ourWorldTitanSite"]);
            var next=KarmaManager.TitanReward(reward,ids[i],Guid.NewGuid(),now.AddDays(1),now.AddDays(1),out _,Guid.NewGuid());
            Assert.False(next.ContainsKey("ourWorldTitanSite"));
            foreach(var key in new[]{"ourWorldTitanDay","ourWorldTitanSite"}) rows[i].MetaData[key]=reward[key];
        }
        rows[0].MetaData["ourWorldAuraDay"]="2026-12-26";
        rows[0].MetaData["ourWorldAuraSite"]="lake";
        rows[1].MetaData["ourWorldLightDay"]="2026-12-26";
        rows[1].MetaData["ourWorldLightSite"]="lake";
        rows[1].MetaData["ourWorldLightStage"]=3;
        var helpers=new Dictionary<string,int>();
        HolonManager.SumPlanetLight(rows,ids.ToHashSet(),helpers,"2026-12-26");
        Assert.Equal(3,helpers["lake"]);
        Assert.Equal(1,helpers["hill"]);
        Assert.Equal("lake",Assert.Single(HolonManager.Restored(helpers)));
        helpers.Clear();
        HolonManager.SumPlanetLight(rows,ids.ToHashSet(),helpers,"2026-12-27");
        Assert.Empty(helpers);
    }

    [Fact]
    public void OnlyTodaysDistinctCompletedMissionsCanLightASite()
    {
        var ids=Enumerable.Range(0,6).Select(_=>Guid.NewGuid()).ToArray();
        var rows=ids.Select(id=>Ledger(id,10)).ToArray();
        const string today="2026-12-26";
        foreach(var row in rows)
        {
            row.MetaData["ourWorldLightDay"]=today;
            row.MetaData["ourWorldLightSite"]="lake";
            row.MetaData["ourWorldLightStage"]=3;
        }
        rows[2].MetaData["ourWorldLightStage"]=2;
        rows[3].MetaData["ourWorldLightDay"]="2026-12-25";
        rows[4].MetaData["ourWorldLightSite"]="park";
        var helpers=new Dictionary<string,int>();
        HolonManager.SumPlanetLight(rows,ids.Take(5).ToHashSet(),helpers,today);
        Assert.Empty(HolonManager.Restored(helpers));
        helpers.Clear();
        HolonManager.SumPlanetLight(rows,ids.ToHashSet(),helpers,today);
        Assert.Equal("lake",Assert.Single(HolonManager.Restored(helpers)));
    }

    [Fact]
    public void PassiveLightRequiresSustainedPresenceAndCountsOncePerHelper()
    {
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        Assert.False(KarmaManager.SustainedLight(now.AddSeconds(-29),now));
        Assert.True(KarmaManager.SustainedLight(now.AddSeconds(-45),now));
        Assert.False(KarmaManager.SustainedLight(now.AddSeconds(-91),now));
        Assert.False(KarmaManager.SustainedLight(now.Date.AddSeconds(-45),now.Date));
        var owner=Guid.NewGuid();
        var row=Ledger(owner,4999);
        const string day="2026-12-26";
        Assert.False(KarmaManager.LeavesLight(row.MetaData,day));
        row.MetaData["totalKarma"]=5000;
        Assert.True(KarmaManager.LeavesLight(row.MetaData,day));
        row.MetaData["ourWorldAuraDay"]=day;
        row.MetaData["ourWorldAuraSite"]="park";
        Assert.False(KarmaManager.LeavesLight(row.MetaData,day));
        var helpers=new Dictionary<string,int>();
        HolonManager.SumPlanetLight(new[]{row},new HashSet<Guid>{owner},helpers,day);
        Assert.Equal(1,helpers["park"]);
        helpers.Clear();
        row.MetaData["ourWorldLightDay"]=day;
        row.MetaData["ourWorldLightStage"]=3;
        row.MetaData["ourWorldLightSite"]="park";
        HolonManager.SumPlanetLight(new[]{row},new HashSet<Guid>{owner},helpers,day);
        Assert.Equal(1,helpers["park"]);
    }

    [Fact]
    public void ArenaReceiptSurvivesRetriesAndReflectsCapsAndDailyLimits()
    {
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var session=Guid.NewGuid();
        var team=new[]{new Pet{Experience=9890,Level=99},new Pet{Experience=9900,Level=100},new Pet{Level=1}};
        var receipt=EggsManager.CelebrateTeam(session,team,now,out bool changed);
        Assert.True(changed);
        Assert.Contains("+35 XP",receipt);
        Assert.Contains("level 100!",receipt);
        Assert.Equal(100,team[0].Level);
        Assert.Equal(receipt,EggsManager.CelebrateTeam(session,team,now,out changed));
        Assert.False(changed);
        Assert.Contains("already",EggsManager.CelebrateTeam(Guid.NewGuid(),team,now,out changed));
        Assert.False(changed);
        Assert.Equal(1,team[0].Progress.Friendship);
        Assert.Contains("+25 XP",EggsManager.CelebrateTeam(Guid.NewGuid(),team,now.AddDays(1),out changed));
        Assert.True(changed);
        Assert.Equal(2,team[0].Progress.Friendship);
    }

    [Fact]
    public void ArenaRewardsRequireEveryOriginalPetExactlyOnce()
    {
        var a=new Pet {Id=Guid.NewGuid(),Element="Air"};
        var b=new Pet {Id=Guid.NewGuid(),Element="Earth",Progress=new PetProgress {ReturnUtc=DateTime.UtcNow.AddHours(1)}};
        var team=new[]{b.Id,a.Id};
        var egg=new Egg {IsHatched=true,Nest=new PetNest(),HatchedPets={null,a,new Pet {Id=a.Id}}};
        var eggs=new Egg[]{null,egg};
        Assert.Null(EggsManager.ResolveArenaPets(team,eggs));
        egg.HatchedPets[2]=b;
        Assert.Equal(new[]{b,a},EggsManager.ResolveArenaPets(team,eggs));
        Assert.Null(HarmonyArenaManager.SelectTeam(Guid.NewGuid(),team,eggs));
        Assert.Null(EggsManager.ResolveArenaPets(new[]{a.Id,a.Id},eggs));
        Assert.Null(EggsManager.ResolveArenaPets(Array.Empty<Guid>(),eggs));
    }

    [Fact]
    public void CelebrationReportsOnlyRealLevelUpsAndRetainsThemOnRetry()
    {
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var session=Guid.NewGuid();
        var team=new[]{new Pet{Level=1,Experience=75},new Pet{Level=9,Experience=899}};
        var receipt=EggsManager.CelebrateTeam(session,team,now,out bool changed);
        Assert.Contains("2 pets leveled up!",receipt);
        team[0].Level=3;
        team[0].Experience=200;
        Assert.Equal(receipt,EggsManager.CelebrateTeam(session,team,now,out changed));
        Assert.False(changed);
        var next=EggsManager.CelebrateTeam(Guid.NewGuid(),team,now.AddDays(1),out changed);
        Assert.DoesNotContain("level",next);
        var max=new[]{new Pet{Level=100,Experience=9900}};
        var full=EggsManager.CelebrateTeam(Guid.NewGuid(),max,now,out changed);
        Assert.Contains("+1 friendship",full);
        Assert.DoesNotContain("XP",full);
        Assert.DoesNotContain("level",full);
    }

    [Fact]
    public void OnlyKeeperAndGuidePresentAtLiftCanRecoverThePage()
    {
        var keeper=Guid.NewGuid();
        var guide=Guid.NewGuid();
        var gate=new CrossTimeManager.Gate{Keeper=keeper,Guide=guide};
        Assert.False(CrossTimeManager.WitnessedRescue(gate,keeper));
        gate.FernRescued=true;
        Assert.True(CrossTimeManager.WitnessedRescue(gate,keeper));
        Assert.False(CrossTimeManager.WitnessedRescue(gate,guide));
        gate.GuideAtRescue=true;
        Assert.True(CrossTimeManager.WitnessedRescue(gate,guide));
        Assert.False(CrossTimeManager.WitnessedRescue(gate,Guid.NewGuid()));
        gate.Keeper=Guid.Empty;
        Assert.False(CrossTimeManager.WitnessedRescue(gate,guide));
    }

    [Fact]
    public void CampaignLocksIgnoreInvalidReceiptsAndLocalKeys()
    {
        var data=new Dictionary<string,object>();
        var gold=Guid.NewGuid();
        foreach(var invalid in new object[]{null,"",Guid.Empty,"missing"})
        {
            data["OurWorld.Echoes.Silver"]=invalid;
            Assert.False(AvatarManager.HasDoorReceipt(data,false));
            Assert.NotNull(AvatarManager.RecordDoorSpend(data,"Our World","gold",gold));
            Assert.False(data.ContainsKey("OurWorld.Echoes.Gold"));
        }
        Assert.Null(AvatarManager.RecordDoorSpend(data,"OQUAKE","silver",Guid.NewGuid()));
        Assert.False(AvatarManager.HasDoorReceipt(data,false));
        Assert.Null(AvatarManager.RecordDoorSpend(data,"ODOOM","silver",Guid.NewGuid()));
        Assert.True(AvatarManager.HasDoorReceipt(data,false));
        Assert.Null(AvatarManager.RecordDoorSpend(data,"Our World","gold",gold));
        Assert.True(AvatarManager.HasDoorReceipt(data,true));
        data["OurWorld.Echoes.Gold"]=Guid.Empty;
        Assert.False(AvatarManager.HasDoorReceipt(data,true));
    }

    [Fact]
    public void RecoverOnlyTheCampaignGrantThatOpenedTheDoor()
    {
        var operation=Guid.NewGuid();
        var item=Guid.NewGuid();
        var metadata=new Dictionary<string,object>{{"OurWorld.Echoes.Gold",item.ToString()}};
        Assert.False(CrossTimeManager.SpentCampaignKey(metadata,operation));
        metadata["Inventory.OperationLedger.v1"]="{\"" + operation + "\":\"" + item + "\"}";
        Assert.False(CrossTimeManager.SpentCampaignKey(metadata,operation));
        metadata["OurWorld.Echoes.Silver"]=Guid.NewGuid().ToString();
        Assert.True(CrossTimeManager.SpentCampaignKey(metadata,operation));
        var firstSilver=metadata["OurWorld.Echoes.Silver"];
        Assert.Null(AvatarManager.RecordDoorSpend(metadata,"ODOOM","silver",Guid.NewGuid()));
        Assert.Null(AvatarManager.RecordDoorSpend(metadata,"Our World","gold",Guid.NewGuid()));
        Assert.Equal(firstSilver,metadata["OurWorld.Echoes.Silver"]);
        Assert.Equal(item.ToString(),metadata["OurWorld.Echoes.Gold"]);
        Assert.True(CrossTimeManager.SpentCampaignKey(metadata,operation));
        Assert.False(CrossTimeManager.SpentCampaignKey(metadata,Guid.NewGuid()));
        metadata["OurWorld.Echoes.Gold"]=Guid.NewGuid().ToString();
        Assert.False(CrossTimeManager.SpentCampaignKey(metadata,operation));
        metadata["Inventory.OperationLedger.v1"]="bad ledger";
        Assert.False(CrossTimeManager.SpentCampaignKey(metadata,operation));
    }

    [Fact]
    public void GateRequiresTheActualCampaignItemBeforeAdvancing()
    {
        const string name="Spiral Workshop Blueprint";
        var item=new InventoryItem { Id=Guid.NewGuid(),Name=name,GameSource="Our World",
            Quantity=1,ItemType=InventoryItemType.QuestItem };
        bool Match()=>CrossTimeManager.MatchesStoryGrant(item,name,InventoryItemType.QuestItem);
        Assert.True(Match());
        item.GameSource="OQUAKE";
        Assert.False(Match());
        item.GameSource="Our World";
        item.ItemType=InventoryItemType.KeyItem;
        Assert.False(Match());
        item.ItemType=InventoryItemType.QuestItem;
        item.Quantity=0;
        Assert.False(Match());
        item.Quantity=1;
        item.Id=Guid.Empty;
        Assert.False(Match());
    }

    [Fact]
    public void CapsuleSearchListsEveryOwnedMatchingPlanWithoutLocationsOrDuplicates()
    {
        var owner=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var visit=new PlaceVisitRecord {Id=Guid.NewGuid(),PlaceId="hidden grove",Category="Forest",VisitedUtc=now};
        var portals=new List<STARNETHolon>();
        for(int i=0;i<10;i++)
        {
            var keeper=i==7?Guid.NewGuid():owner;
            var gate=new CrossTimeManager.Gate {Keeper=keeper,Stage=i==0?"Bloom":"Buried",
                Sanctuary=i==8,Landmark=i==9?"elsewhere":visit.PlaceId,Revision=8,Until=now.AddDays(-1)};
            portals.Add(new STARNETHolon(HolonType.Portal){Id=Guid.NewGuid(),ParentHolonId=keeper,
                CreatedByAvatarId=keeper,MetaData=new Dictionary<string,object>{
                    ["ourworld.crossTime.v1"]=Newtonsoft.Json.JsonConvert.SerializeObject(gate)}});
        }
        portals.Add(portals[2]);
        var result=CrossTimeManager.LocateCapsule(owner,portals,new[]{visit},false,now);
        Assert.Equal("Buried",result.Stage);
        Assert.Equal(7,result.RecentRescues.Length);
        Assert.Equal(result.SessionId,result.RecentRescues[0].SessionId);
        Assert.Equal(portals[0].Id,result.RecentRescues.Last().SessionId);
        Assert.Equal(portals.Take(7).Select(p=>p.Id).OrderBy(id=>id).ToArray(),
            result.RecentRescues.Select(p=>p.SessionId).OrderBy(id=>id).ToArray());
        Assert.DoesNotContain(visit.PlaceId,Newtonsoft.Json.JsonConvert.SerializeObject(result));
    }

    [Fact]
    public void StoryOnlyCountsKeysTheGameCanAddressInInventory()
    {
        foreach(bool gold in new[]{false,true})
        {
            var source=gold?"Our World":"ODOOM";
            var name=gold?"Golden_Key":"Silver_Key";
            var broken=new InventoryItem{Id=Guid.Empty,GameSource=source,Name=name,Quantity=1};
            var usable=new InventoryItem{Id=Guid.NewGuid(),GameSource=source,Name=name,Quantity=1};
            Assert.False(CrossTimeManager.CarriesKey(new[]{broken},gold));
            Assert.True(CrossTimeManager.CarriesKey(new[]{broken,usable},gold));
            usable.Quantity=0;
            Assert.False(CrossTimeManager.CarriesKey(new[]{broken,usable},gold));
        }
    }

    [Fact]
    public void CarryingAKeyDoesNotMeanTheDoorWasOpened()
    {
        var key=new InventoryItem {Id=Guid.NewGuid(),Name="Silver_Key",GameSource="ODOOM",Quantity=1};
        var bag=new[]{key};
        Assert.True(CrossTimeManager.CarriesKey(bag,false));
        key.Name="Golden Key";
        Assert.False(CrossTimeManager.CarriesKey(bag,true));
        key.GameSource="Our World";
        Assert.True(CrossTimeManager.CarriesKey(bag,true));
        key.Quantity=0;
        Assert.False(CrossTimeManager.CarriesKey(bag,true));
    }

    [Fact]
    public void FestivalEggKeepsDiscoveryPinAfterStorageWithoutChangingItsScoreOrPower()
    {
        var discovered=new DateTime(2026,12,24,23,59,59,DateTimeKind.Utc);
        var id=Guid.NewGuid();
        Egg Find(DateTime date,EggDiscoveryMethod method)
        {
            var egg=new Egg{Id=id,DiscoveredAt=date,DiscoveryMethod=method,Tags=new(){"egg","common","ourworldnest"}};
            PetNest.Prepare(egg,true,"Park");
            return egg;
        }
        var festival=Find(discovered,EggDiscoveryMethod.OurWorldNest);
        Assert.Equal("Christmas",Find(discovered.AddSeconds(1),EggDiscoveryMethod.OurWorldNest).Nest.Festival);
        Assert.Equal("Halloween",PetNest.Celebration(new DateTime(2026,10,31)));
        Assert.Null(PetNest.Celebration(new DateTime(2026,11,1)));
        Assert.Null(PetNest.Celebration(new DateTime(2026,4,2)));
        for(int i=3;i<=6;i++) Assert.Equal("Easter",PetNest.Celebration(new DateTime(2026,4,i)));
        Assert.Null(PetNest.Celebration(new DateTime(2026,4,7)));
        Assert.Equal("Easter",PetNest.Celebration(new DateTime(2027,3,28)));
        Assert.Equal("Easter",PetNest.Celebration(new DateTime(2008,3,23)));
        var ordinary=Find(discovered.AddDays(-7),EggDiscoveryMethod.OurWorldNest);
        Assert.Null(ordinary.Nest.Festival);
        Assert.Null(Find(discovered,EggDiscoveryMethod.PetExpedition).Nest.Festival);
        Assert.Equal(EggsManager.CalculateEggScore(ordinary),EggsManager.CalculateEggScore(festival));
        Assert.Equal(ordinary.Nest.Minutes,festival.Nest.Minutes);
        var nest=Newtonsoft.Json.JsonConvert.DeserializeObject<PetNest>(Newtonsoft.Json.JsonConvert.SerializeObject(festival.Nest));
        var pet=nest.Hatch(id,discovered.AddMonths(1));
        Assert.Equal("Aurora",pet.Metadata["festival"]);
        Assert.Equal(ordinary.Nest.Hatch(id,discovered.AddDays(1)).Species,pet.Species);
        Assert.Equal(ordinary.Nest.HatchLevel,pet.Level);
        Assert.Equal("Starfall",PetNest.Celebration(new DateTime(2026,12,31)));
        Assert.Equal("Starfall",PetNest.Celebration(new DateTime(2027,1,3)));
        Assert.Null(PetNest.Celebration(new DateTime(2027,1,4)));
        Assert.Equal("Blossom",PetNest.Celebration(new DateTime(2027,3,20)));
        Assert.Equal("Sunbeam",PetNest.Celebration(new DateTime(2027,6,21)));
        Assert.Equal("Harvest",PetNest.Celebration(new DateTime(2027,9,22)));
    }

    [Fact]
    public void SeasonalEggRepairUsesDiscoveryDaysAndRespectsDeductions()
    {
        var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var actor=Guid.NewGuid();
        Egg Find(DateTime when)=>new Egg{AvatarId=actor,Id=Guid.NewGuid(),DiscoveredAt=when,EggType=EggType.Gold};
        var yesterday=Find(now.AddDays(-1));
        var today=Find(now);
        var trip=Find(now);
        trip.DiscoveryMethod=EggDiscoveryMethod.PetExpedition;
        var foreign=Find(now);
        foreign.AvatarId=Guid.NewGuid();
        var eggs=new[]{yesterday,today,today,trip,foreign,Find(now.AddDays(1)),Find(now.AddMonths(-1))};
        var board=new List<LeaderboardEntry>();
        var data=new Dictionary<string,object>();
        bool Sync(IEnumerable<Egg> bag)=>CompetitionManager.ProjectEggSeason(board,data,actor,SeasonType.Weekly,bag,now,5);
        Assert.True(Sync(eggs));
        var mine=Assert.Single(board);
        Assert.Equal(10L,mine.Score);
        Assert.Equal(5L,mine.GainToday);
        mine.Score-=2;
        Assert.False(Sync(eggs));
        Assert.False(Sync(new[]{yesterday}));
        Assert.Equal(8L,mine.Score);
        board.Clear();
        data.Clear();
        Assert.True(CompetitionManager.ProjectEggSeason(board,data,actor,SeasonType.Daily,eggs,now,0));
        Assert.Equal(EggsManager.CalculateEggScore(today),Assert.Single(board).Score);
    }

    [Fact]
    public void RecheckingTheLastEggEventSeatRejectsAStaleJoinAndKeepsRetriesSafe()
    {
        var now=DateTime.UtcNow;
        var game=new Tournament{CompetitionType=CompetitionType.EggCollection,Status=TournamentStatus.Registration,
            RegistrationStart=now.AddMinutes(-5),RegistrationEnd=now.AddMinutes(5),EndDate=now.AddHours(1),MaxParticipants=1};
        var first=Guid.NewGuid();
        var other=Guid.NewGuid();
        var games=new List<Tournament>{game};
        var upcoming=CompetitionManager.EggCard(game,other,now.AddMinutes(-6));
        Assert.Equal(game.RegistrationStart,upcoming.RegistrationOpensUtc);
        Assert.False(upcoming.CanJoin);
        Assert.Null(upcoming.RegistrationClosesUtc);
        Assert.Equal(game.RegistrationEnd,CompetitionManager.EggCard(game,other,game.RegistrationEnd).RegistrationClosesUtc);
        Assert.Null(CompetitionManager.EggCard(game,other,game.RegistrationEnd.AddTicks(1)).RegistrationClosesUtc);
        Assert.True(CompetitionManager.EggCard(game,other,game.RegistrationStart).CanJoin);
        Assert.False(CompetitionManager.EggCard(game,other,now.AddMinutes(6)).CanJoin);
        var stale=Newtonsoft.Json.JsonConvert.DeserializeObject<List<Tournament>>(Newtonsoft.Json.JsonConvert.SerializeObject(games));
        Assert.True(CompetitionManager.JoinEggEvent(stale,game.Id,other,now));
        Assert.True(CompetitionManager.JoinEggEvent(games,game.Id,first,now));
        var last=CompetitionManager.EggCard(game,other,now);
        Assert.True(last.Full);
        Assert.False(last.CanJoin);
        Assert.False(last.Joined);
        Assert.Null(last.RegistrationOpensUtc);
        Assert.Null(last.RegistrationClosesUtc);
        Assert.True(CompetitionManager.EggCard(game,first,now).Joined);
        Assert.Throws<InvalidOperationException>(()=>CompetitionManager.JoinEggEvent(games,game.Id,other,now));
        Assert.False(CompetitionManager.JoinEggEvent(games,game.Id,first,now.AddHours(2)));
        Assert.Equal(first,Assert.Single(game.Participants).AvatarId);
        Assert.Equal(1,game.CurrentParticipants);
    }

    [Fact]
    public void EditingAnEggEventPreservesLiveScoresAndShells()
    {
        var helper=new TournamentParticipant{AvatarId=Guid.NewGuid(),Score=35,Stats=new(){{"communityShell","Aurora"}}};
        var game=new Tournament{CompetitionType=CompetitionType.EggCollection,Participants=new(){helper}};
        var games=new List<Tournament>{game};
        var edit=new Tournament{Id=game.Id,Name="New name",CompetitionType=CompetitionType.EggCollection,
            Participants=new(){new TournamentParticipant{AvatarId=Guid.NewGuid(),Score=500}}};
        Assert.True(CompetitionManager.PublishEggEvent(games,edit));
        Assert.Equal(edit.Name,games[0].Name);
        var persisted=Assert.Single(games[0].Participants);
        Assert.Equal(helper.AvatarId,persisted.AvatarId);
        Assert.Equal(35L,persisted.Score);
        Assert.Equal("Aurora",persisted.Stats["communityShell"]);
        Assert.True(CompetitionManager.PublishEggEvent(new List<Tournament>(),edit));
    }

    [Fact]
    public void ScheduledEggEventsOpenPlayAndCloseWithoutAnOnlineHost()
    {
        var start=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var game=new Tournament{CompetitionType=CompetitionType.EggCollection,Status=TournamentStatus.Upcoming,
            RegistrationStart=start.AddHours(-1),RegistrationEnd=start.AddMinutes(1),StartDate=start,EndDate=start.AddHours(1)};
        void At(DateTime time,TournamentStatus expected)
        {
            CompetitionManager.AdvanceEggSchedule(game,time);
            Assert.Equal(expected,game.Status);
        }
        At(game.RegistrationStart.AddTicks(-1),TournamentStatus.Upcoming);
        At(game.RegistrationStart,TournamentStatus.Registration);
        At(game.RegistrationEnd,TournamentStatus.Registration);
        At(game.RegistrationEnd.AddTicks(1),TournamentStatus.Active);
        At(game.EndDate,TournamentStatus.Completed);
        foreach(var status in new[]{TournamentStatus.Cancelled,TournamentStatus.Paused,TournamentStatus.Completed})
        {
            game.Status=status;
            At(start.AddMinutes(2),status);
        }
        game.Status=TournamentStatus.Upcoming;
        At(game.EndDate.AddDays(1),TournamentStatus.Completed);
    }

    [Fact]
    public void ClosingBellCanRecoverShellWithoutRewritingRanks()
    {
        var end=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
        var helper=new TournamentParticipant{AvatarId=Guid.NewGuid(),JoinedAt=end.AddMinutes(-5),Rank=3};
        var game=new Tournament{CompetitionType=CompetitionType.EggCollection,Status=TournamentStatus.Completed,
            StartDate=end.AddHours(-1),EndDate=end,Participants=new(){helper,
                new TournamentParticipant{AvatarId=Guid.NewGuid(),Score=10,Rank=1},
                new TournamentParticipant{AvatarId=Guid.NewGuid(),Score=5,Rank=2}}};
        var find=new Egg{Id=Guid.NewGuid(),AvatarId=helper.AvatarId,Nest=new PetNest(),DiscoveredAt=end};
        bool Recover()=>CompetitionManager.RecoverEggShells(new[]{game},helper.AvatarId,new[]{find,find},end.AddDays(1));
        Assert.False(Recover());
        find.DiscoveredAt=end.AddMinutes(-6);
        Assert.False(Recover());
        find.DiscoveredAt=end.AddSeconds(-1);
        find.DiscoveryMethod=EggDiscoveryMethod.PetExpedition;
        Assert.False(Recover());
        find.DiscoveryMethod=default;
        Assert.True(Recover());
        Assert.False(Recover());
        Assert.Equal(0L,helper.Score);
        Assert.Equal(3,helper.Rank);
        var foreign=new Egg{Id=Guid.NewGuid(),AvatarId=Guid.NewGuid(),Nest=new PetNest(),DiscoveredAt=find.DiscoveredAt};
        var report=CompetitionManager.EggCard(game,helper.AvatarId,end,new[]{find,foreign,find});
        Assert.True(report.Closed);
        Assert.True(report.Recovered);
        Assert.Equal(0L,report.Score);
        var group=Assert.Single(report.Finds);
        Assert.Equal(1,group.Count);
        Assert.Equal(EggsManager.CalculateEggScore(find),group.PointsEach);
        Assert.Equal(group.PointsEach,report.UnrankedPoints);
        var leader=game.Participants[1];
        var first=new Egg{Id=Guid.NewGuid(),AvatarId=leader.AvatarId,Nest=new PetNest(),DiscoveredAt=find.DiscoveredAt};
        var second=new Egg{Id=Guid.NewGuid(),AvatarId=leader.AvatarId,Nest=new PetNest(),DiscoveredAt=find.DiscoveredAt};
        leader.JoinedAt=game.StartDate;
        leader.Score=EggsManager.CalculateEggScore(first);
        var mixed=new[]{first,second,second,foreign};
        var partial=CompetitionManager.EggCard(game,leader.AvatarId,end,mixed);
        Assert.True(leader.Score>0);
        Assert.Equal(leader.Score,partial.Score);
        Assert.Equal(EggsManager.CalculateEggScore(second),partial.UnrankedPoints);
        Assert.Equal(0L,CompetitionManager.EggCard(game,leader.AvatarId,end.AddTicks(-1),mixed).UnrankedPoints);
        Assert.Equal(0L,CompetitionManager.EggCard(game,leader.AvatarId,end,null).UnrankedPoints);
        Assert.Null(CompetitionManager.EggCard(game,Guid.NewGuid(),end,new[]{find}).Finds);
        foreach(var participant in game.Participants)
        {
            var card=CompetitionManager.EggCard(game,participant.AvatarId,end.AddDays(1));
            Assert.Equal("Aurora",card.Shell);
            Assert.Equal(3,card.Helpers);
            Assert.False(card.Playing);
        }
    }

    [Fact]
    public void RiverRemembersApproachesAcrossClientsAndOldSaves()
    {
        var endings=new HashSet<string>();
        foreach(var route in new[]{"GGGGGGGG","CCCCCCCC","GCGCGCGC"})
        {
            var state=new WorldJourney();
            for(int i=0;i<48 && state.Chapter<8;i++)
            {
                bool grove=route[state.Chapter]=='G';
                var action=(state.Dream()?"dream/":"awake/")+(grove?"grove":"crystal");
                var op=Guid.NewGuid();
                int revision=state.Revision;
                Assert.True(state.Apply(action,revision,op));
                state=Newtonsoft.Json.JsonConvert.DeserializeObject<WorldJourney>(
                    Newtonsoft.Json.JsonConvert.SerializeObject(state));
                Assert.True(state.Apply(action,revision,op));
                Assert.Equal(revision+1,state.Revision);
                Assert.True(state.Valid());
            }
            Assert.Equal(route,state.RiverChoices);
            Assert.True(endings.Add(state.RiverEnding()));
        }
        var old=new WorldJourney{Chapter=2,Progress=5};
        Assert.True(old.Valid());
        Assert.False(old.Apply("awake/grove",0,Guid.NewGuid()));
        Assert.True(old.Apply("dream/grove",0,Guid.NewGuid()));
        Assert.Equal("--G",old.RiverChoices);
        Assert.Equal(2,old.ApproachPower(false));
        Assert.Equal(1,old.ApproachPower(true));
        old.CrystalWork=1;
        Assert.False(old.Valid());
    }

    [Fact]
    public void LitTowersPersistAcrossDailyResetsAndRecoverTheLastLegacyCast()
    {
        var data=new Dictionary<string,object>{{"ourWorldLightDay","2026-12-26"},{"ourWorldLightStage",3},{"ourWorldLightSite","park"}};
        var next=KarmaManager.ReadLight(data,"2026-12-27","park");
        Assert.Equal(0,next.Stage);
        Assert.Equal("park",Assert.Single(next.Towers));
        Assert.Empty(KarmaManager.ReadLight(data,"2026-12-27","lake").Towers);
        data["ourWorldLitTowers"]=Newtonsoft.Json.JsonConvert.SerializeObject(KarmaManager.LitTowers(data));
        data["ourWorldLightSite"]="lake";
        data["ourWorldLightStage"]=2;
        Assert.Equal("park",Assert.Single(KarmaManager.LitTowers(data)));
        data["ourWorldLightStage"]=3;
        Assert.Equal(2,KarmaManager.LitTowers(data).Count);
    }

    [Fact]
    public void LightRequiresSamePlaceDayAndNextStep()
    {
        var data=new Dictionary<string,object>{{"ourWorldLightDay","2026-12-26"},{"ourWorldLightStage",2},{"ourWorldLightSite","park"}};
        var cmd=new LightCommand{Action="Cast",Day="2026-12-26"};
        Assert.False(KarmaManager.CanLight(KarmaManager.ReadLight(data,cmd.Day,"river"),cmd));
        Assert.False(KarmaManager.CanLight(KarmaManager.ReadLight(data,"2026-12-27","park"),cmd));
        Assert.True(KarmaManager.CanLight(KarmaManager.ReadLight(data,cmd.Day,"park"),cmd));
        data["ourWorldLightStage"]=3;
        Assert.False(KarmaManager.CanLight(KarmaManager.ReadLight(data,cmd.Day,"park"),cmd));
        data.Clear();
        Assert.False(KarmaManager.CanLight(KarmaManager.ReadLight(data,cmd.Day,"park"),cmd));
    }

    [Fact]
    public void SharedTurnCannotApplyTwice()
    {
        var journey=new WorldJourney();
        var op=Guid.NewGuid();
        Assert.True(journey.Apply("awake",0,op));
        Assert.True(journey.Apply("awake",0,op));
        Assert.False(journey.Apply("dream",0,op));
        Assert.False(journey.Apply("awake",0,Guid.NewGuid()));
        Assert.Equal(1,journey.Progress);
    }
}

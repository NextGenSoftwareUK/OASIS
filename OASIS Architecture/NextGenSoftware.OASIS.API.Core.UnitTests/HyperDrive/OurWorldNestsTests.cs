using NextGenSoftware.OASIS.API.Core.Serialization;
using FluentAssertions;
using Moq;
using System.IdentityModel.Tokens.Jwt;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Services;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;
using Newtonsoft.Json.Linq;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    [Fact]
    public void DeferredCleanupOnlyWarmsEggsAlreadyIncubatingAtPickup()
    {
        var now = new System.DateTime(2027,1,2,13,0,0,System.DateTimeKind.Utc);
        var visit = now.AddHours(-1);
        var pickup = now.AddMinutes(-5);
        Assert.True(PetNest.CleanupWindow(pickup,visit,now));
        Assert.False(PetNest.CleanupWindow(visit.AddSeconds(-1),visit,now));
        Assert.False(PetNest.CleanupWindow(now.AddSeconds(1),visit,now));
        Assert.False(PetNest.CleanupWindow(pickup,visit,now.AddDays(1)));
        var nest = new PetNest { ReadyUtc=now.AddSeconds(30), StartedUtc=pickup.AddSeconds(1) };
        Assert.False(nest.ApplyObservedCleanup(pickup,visit,now));
        nest.StartedUtc=visit;
        Assert.False(nest.ApplyObservedCleanup(pickup,now,now));
        Assert.True(nest.ApplyObservedCleanup(pickup,visit,now));
        Assert.False(nest.ApplyObservedCleanup(pickup,visit,now));
        Assert.Equal(now,nest.ReadyUtc);
        Assert.Equal(1,nest.BonusMinutes);
    }

    [Fact]
    public void TitanBeamRequiresLiveTowerAndRechargesAfterRepair()
    {
        var now=DateTime.UtcNow;
        var battle=new HarmonyArenaManager.Match { Mode="Restore", Begun=true, Until=now.AddMinutes(5),
            BeamSite=Guid.NewGuid(), BeamLevel=1, NextBeamUtc=now, SurgeStone=Guid.NewGuid() };
        battle.Players.Add(new HarmonyArenaManager.Side());
        battle.Players.Add(new HarmonyArenaManager.Side());
        HarmonyArenaManager.CheckBeamHealth(battle,false,now);
        Assert.Null(battle.NextBeamUtc);
        Assert.Equal(0,HarmonyArenaManager.StarBeam(battle,now.AddMinutes(1),100));
        Assert.NotEqual(Guid.Empty,battle.SurgeStone);
        var repair=now.AddMinutes(2);
        HarmonyArenaManager.CheckBeamHealth(battle,true,repair);
        var due=repair.AddSeconds(HarmonyArenaManager.VillageDelay(battle));
        Assert.Equal(due,battle.NextBeamUtc);
        Assert.Equal(0,HarmonyArenaManager.StarBeam(battle,due.AddTicks(-1),100));
        HarmonyArenaManager.CheckBeamHealth(battle,true,due);
        Assert.True(HarmonyArenaManager.StarBeam(battle,due,100)>0);
        Assert.Equal(0,HarmonyArenaManager.StarBeam(battle,due,100));
    }

    [Theory]
    [InlineData(0, true, false, "Tiny", EggRarity.Common, 1)]
    [InlineData(100, false, false, "Small", EggRarity.Uncommon, 1)]
    [InlineData(170, false, false, "Medium", EggRarity.Rare, 2)]
    [InlineData(212, false, false, "Large", EggRarity.Epic, 3)]
    [InlineData(236, false, false, "Giant", EggRarity.Epic, 4)]
    [InlineData(248, false, false, "Legendary", EggRarity.Legendary, 5)]
    [InlineData(254, false, false, "Mythical", EggRarity.Mythic, 6)]
    [InlineData(255, true, true, "Tiny", EggRarity.Common, 1)]
    [InlineData(1, false, true, "Medium", EggRarity.Rare, 2)]
    public void OurWorldNestSizeSetsDiscoveryAndHatchLevel(int roll,bool first,bool scout,string size,EggRarity rarity,int level)
    {
        var bytes=new byte[16];
        bytes[1]=(byte)roll;
        bytes[15]=1;
        var egg=new Egg {Id=new Guid(bytes),DiscoveredAt=DateTime.UtcNow,Tags=new(){"egg","common","ourworldnest"}};
        PetNest.Prepare(egg,first,"Lake",scout);
        Assert.Equal(EggType.Water,egg.EggType);
        Assert.Equal(size,egg.Nest.Size);
        Assert.Equal(rarity,egg.Rarity);
        Assert.Equal(rarity.ToString(),egg.Nest.RarityName);
        Assert.Equal(rarity.ToString().ToLowerInvariant(),egg.Tags[1]);
        var pet=egg.Nest.Hatch(egg.Id,egg.Nest.ReadyUtc);
        Assert.Equal(level,pet.Level);
        Assert.Equal((level-1)*100,pet.Experience);
        PetProgress.Award(pet,25);
        Assert.Equal(level,pet.Level);
    }

    [Fact]
    public void CrossTimeRequiresAConfirmedProfileForTheRequestedAvatar()
    {
        var actor=Guid.NewGuid();
        var profile=new OASISResult<IAvatarDetail>{Result=new AvatarDetail{Id=actor}};
        Assert.True(AvatarManager.ConfirmedProfile(profile,actor));
        Assert.False(AvatarManager.ConfirmedProfile(profile,Guid.NewGuid()));
        Assert.False(AvatarManager.ConfirmedProfile(null,actor));
        profile.IsWarning=true;
        Assert.False(AvatarManager.ConfirmedProfile(profile,actor));
        profile.IsWarning=false;
        profile.IsError=true;
        Assert.False(AvatarManager.ConfirmedProfile(profile,actor));
        profile.IsError=false;
        profile.Result=null;
        Assert.False(AvatarManager.ConfirmedProfile(profile,actor));
    }

    [Fact]
    public void CleanupSharesDailyCapAndNeverReplaysOrGoesPastReady()
    {
        var now = new DateTime(2026,12,23,15,0,0,DateTimeKind.Utc);
        var nest = new PetNest { ReadyUtc=now.AddDays(2), Stored=true };
        Assert.False(nest.ApplyCleanup(now));
        nest.Stored=false;
        Assert.True(nest.ApplyCleanup(now));
        Assert.False(nest.ApplyCleanup(now.AddHours(2)));
        Assert.Equal(1,nest.BonusMinutes);
        Assert.Equal(now.AddDays(2).AddMinutes(-1),nest.ReadyUtc);
        Assert.True(nest.ApplyCleanup(now.AddDays(1)));
        Assert.Equal(1,nest.BonusMinutes);
        Assert.False(nest.ApplyCleanup(now));
        var nearly = new PetNest { ReadyUtc=now.AddSeconds(30), ActivityDay=now.Date, BonusMinutes=10 };
        Assert.False(nearly.ApplyCleanup(now));
        nearly.BonusMinutes=9;
        Assert.True(nearly.ApplyCleanup(now));
        Assert.Equal(now,nearly.ReadyUtc);
        Assert.Equal(10,nearly.BonusMinutes);
    }

    [Fact]
    public void OurWorldTournamentShellNeedsDistinctHelpersAndSurvivesReplays()
    {
        var now=new DateTime(2026,12,21,12,0,0,DateTimeKind.Utc);
        var a=new TournamentParticipant {AvatarId=Guid.NewGuid(),Score=2};
        var b=new TournamentParticipant {AvatarId=Guid.NewGuid(),Score=1};
        var c=new TournamentParticipant {AvatarId=Guid.NewGuid()};
        var t=new Tournament {CompetitionType=CompetitionType.EggCollection, Status=TournamentStatus.Active,
            StartDate=now.AddDays(-1),EndDate=now.AddDays(1),Participants=new(){a,b,c,a}};
        bool Sync()=>CompetitionManager.ProjectEggEvents(new[]{t},a.AvatarId,Array.Empty<Egg>(),now);
        Assert.False(Sync());
        Assert.Equal(2,CompetitionManager.EggCard(t,a.AvatarId,now).Helpers);
        c.Score=1;
        Assert.True(Sync());
        Assert.False(Sync());
        foreach(var p in t.Participants)
            Assert.Equal("Aurora",CompetitionManager.EggCard(t,p.AvatarId,now).Shell);
        Assert.Null(CompetitionManager.EggCard(t,Guid.NewGuid(),now).Shell);
    }

    [Fact]
    public void OurWorldTournamentScoresArePrivateBoundedAndReplaySafe()
    {
        var now=DateTime.UtcNow;
        var me=new TournamentParticipant {AvatarId=Guid.NewGuid(), JoinedAt=now.AddMinutes(-10)};
        var rival=new TournamentParticipant {AvatarId=Guid.NewGuid(), AvatarName="Hidden rival", Score=1};
        var game=new Tournament { CompetitionType=CompetitionType.EggCollection,Status=TournamentStatus.Active,
            StartDate=now.AddMinutes(-5), EndDate=now.AddMinutes(5), Participants=new(){me,rival} };
        Egg Found(Guid who,int minutes)=>new(){Id=Guid.NewGuid(),AvatarId=who,Nest=new PetNest(),
            EggType=EggType.Fire,Rarity=EggRarity.Common,DiscoveredAt=now.AddMinutes(minutes)};
        var first=Found(me.AvatarId,-3);
        var ordinary=Found(me.AvatarId,-1);
        ordinary.Nest=null;
        var eggs=new[]{first,first,Found(me.AvatarId,-6),Found(me.AvatarId,1),Found(rival.AvatarId,-1),ordinary};
        bool Sync()=>CompetitionManager.ProjectEggEvents(new[]{game},me.AvatarId,eggs,now);
        Assert.True(Sync());
        Assert.Equal(EggsManager.CalculateEggScore(first),me.Score);
        Assert.False(Sync());
        Assert.Equal(1,me.Rank);
        Assert.Equal(2,rival.Rank);
        rival.Score=me.Score;
        Assert.Equal(1,CompetitionManager.EggCard(game,rival.AvatarId,now).Rank);
        var card=CompetitionManager.EggCard(game,me.AvatarId,now);
        Assert.True(card.Joined && card.Playing && !card.CanJoin);
        var json=Newtonsoft.Json.JsonConvert.SerializeObject(card);
        Assert.DoesNotContain("Hidden rival",json);
        Assert.DoesNotContain(rival.AvatarId.ToString(),json);
        me.Score=0;
        me.JoinedAt=now;
        Assert.False(Sync());
        me.JoinedAt=now.AddHours(-1);
        game.EndDate=now;
        Assert.False(Sync());
        game.EndDate=now.AddHours(1);
        game.Status=TournamentStatus.Registration;
        game.RegistrationStart=now.AddHours(-1);
        game.RegistrationEnd=now.AddMinutes(2);
        Assert.False(Sync());
        Assert.True(CompetitionManager.EggCard(game,Guid.NewGuid(),now).CanJoin);
        game.MaxParticipants=2;
        Assert.False(CompetitionManager.EggCard(game,Guid.NewGuid(),now).CanJoin);
    }

    [Fact]
    public void CrossTimeCapsulesCanBeRecoveredWithoutRememberingTheGateCode()
    {
        var owner=Guid.NewGuid();
        var guide=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var gate=new CrossTimeManager.Gate { Keeper=owner, Guide=guide, Stage="Buried",
            Landmark="forest", Revision=10, Until=now.AddDays(-7) };
        var portal=new STARNETHolon(HolonType.Portal) { Id=Guid.NewGuid(), ParentHolonId=owner,
            CreatedByAvatarId=owner, MetaData=new Dictionary<string,object>() };
        var visit=new PlaceVisitRecord { Id=Guid.NewGuid(),PlaceId="forest",Category="Forest",VisitedUtc=now };
        CrossTimeView Find(Guid actor,bool home=false)
        {
            portal.MetaData["ourworld.crossTime.v1"]=Newtonsoft.Json.JsonConvert.SerializeObject(gate);
            return CrossTimeManager.LocateCapsule(actor,new IHolon[]{portal},new[]{visit},home,now);
        }
        Assert.Equal("Empty",Find(guide).Stage);
        Assert.Equal("Empty",Find(owner,true).Stage);
        visit.VisitedUtc=now.AddMinutes(-2);
        Assert.Equal("Empty",Find(owner).Stage);
        visit.VisitedUtc=now;
        visit.PlaceId="other";
        Assert.Equal("Empty",Find(owner).Stage);
        visit.PlaceId="forest";
        var found=Find(owner);
        Assert.Equal(portal.Id,found.SessionId);
        Assert.Contains("Unearth",found.Actions);
        Assert.DoesNotContain("forest",Newtonsoft.Json.JsonConvert.SerializeObject(found));
        gate.Stage="Bloom";
        Assert.Contains("FindKey",Find(owner).Actions);
        gate.KeyCollected=true;
        Assert.Equal("Empty",Find(owner).Stage);
        gate.Sanctuary=true;
        gate.KeyCollected=false;
        Assert.Equal("Empty",Find(owner).Stage);
        Assert.Equal(portal.Id,Find(owner,true).SessionId);
    }

    [Fact]
    public void CrossTimePresenceKeepsOnlyEightCurrentChecksOutsideHistory()
    {
        var now = DateTime.UtcNow;
        var actor = Guid.NewGuid();
        Assert.Equal(KarmaManager.OutdoorId(actor),KarmaManager.OutdoorId(actor));
        Assert.NotEqual(KarmaManager.OutdoorId(actor),KarmaManager.OutdoorId(Guid.NewGuid()));
        var checks = Enumerable.Range(1,12).ToDictionary(_=>Guid.NewGuid(),i=>now.AddSeconds(-i));
        checks.Add(Guid.NewGuid(),now.AddSeconds(1));
        checks.Add(Guid.NewGuid(),now.AddSeconds(-91));
        var recent = KarmaManager.RecentChecks(Newtonsoft.Json.JsonConvert.SerializeObject(checks),now);
        Assert.Equal(8,recent.Count);
        Assert.All(recent.Values,t=>Assert.InRange(t,now.AddSeconds(-8),now));
        Assert.DoesNotContain("LastPresenceUtc",Newtonsoft.Json.JsonConvert.SerializeObject(
            new PlaceVisitRecord{LastPresenceUtc=now}));
    }

    [Fact]
    public void CrossTimeRecentVisitExpiresWithoutChangingArrival()
    {
        var now = DateTime.UtcNow;
        var visit = new PlaceVisitRecord { VisitedUtc = now.AddDays(-1) };
        Assert.False(visit.IsRecent(now));
        visit.LastPresenceUtc = now.AddSeconds(-90);
        Assert.True(visit.IsRecent(now));
        Assert.False(visit.IsRecent(now.AddSeconds(1)));
        visit.LastPresenceUtc = now.AddMinutes(1);
        Assert.False(visit.IsRecent(now));
        Assert.Equal(now.AddDays(-1), visit.VisitedUtc);
    }

    [Fact]
    public void ParkKeyWaitsForSilverWithoutBlockingOrdinaryDoors()
    {
        var meta = new Dictionary<string,object>();
        var silver = Guid.NewGuid();
        var gold = Guid.NewGuid();
        Assert.Null(AvatarManager.RecordDoorSpend(meta,"OQUAKE","gold",gold));
        Assert.Null(AvatarManager.RecordDoorSpend(meta,"OQUAKE","silver",silver));
        Assert.NotNull(AvatarManager.RecordDoorSpend(meta,"Our World","gold",gold));
        Assert.Empty(meta);
        Assert.Null(AvatarManager.RecordDoorSpend(meta,"ODOOM","silver",silver));
        Assert.Null(AvatarManager.RecordDoorSpend(meta,"Our World","gold",gold));
        Assert.Equal(silver.ToString("D"),meta["OurWorld.Echoes.Silver"]);
        Assert.Equal(gold.ToString("D"),meta["OurWorld.Echoes.Gold"]);
    }

    [Fact]
    public void NestActivityIsBoundedAndReplaySafe()
    {
        var now=DateTime.UtcNow.Date.AddHours(12);
        var actor=Guid.NewGuid();
        var start=now.AddMinutes(-30);
        var nest=new PetNest { ReadyUtc=now.AddHours(1) };
        KarmaTransaction Walk()=>new(){ AvatarId=actor,Id=Guid.NewGuid(),SourceType=KarmaSourceType.Game,
            Timestamp=now,Amount=10,Description="Walking reward" };
        var walks=Enumerable.Range(0,5).Select(_=>Walk()).ToList();
        var other=Walk(); other.AvatarId=Guid.NewGuid(); walks.Add(other);
        var old=Walk(); old.Timestamp=start.AddMinutes(-1); walks.Add(old);
        nest.ApplyActivity(actor,start,now,walks);
        nest.ApplyActivity(actor,start,now,walks);
        Assert.Equal(1,nest.BonusMinutes);
        Assert.Equal(0,nest.WalkingRemainder);
        var water=Enumerable.Range(0,20).Select(_=>new KarmaTransaction { AvatarId=actor,Id=Guid.NewGuid(),
            Timestamp=now,Amount=50,SourceType=KarmaSourceType.Game,RelatedEntityId=Guid.NewGuid(),
            Description="Our World | Gardening | Watered a tree" });
        nest.ApplyActivity(actor,start,now,water);
        Assert.Equal(10,nest.BonusMinutes);
        Assert.Equal(now.AddMinutes(50),nest.ReadyUtc);
    }

    [Fact]
    public void NestBonusesRequireContinuousPresence()
    {
        var now=DateTime.UtcNow;
        var nest=new PetNest { ReadyUtc=now.AddHours(1) };
        nest.Warm(now,true);
        nest.Warm(now.AddSeconds(30),true);
        nest.Warm(now.AddMinutes(5),true);
        Assert.Equal(now.AddMinutes(59),nest.ReadyUtc);
        Assert.Equal(3,PetNest.Capacity(0));
        Assert.Equal(6,PetNest.Capacity(50));
        Assert.Equal(0,PetNest.Shelf(0));
        Assert.Equal(6,PetNest.Shelf(1));
    }

    [Fact]
    public void HitPreviewsMatchBothSeatsAndDoNotSpendShieldsOrBoosts()
    {
        var now=DateTime.UtcNow;
        foreach(var mode in new[]{"Duel","Restore","Rescue","Practice"})
        foreach(var seat in mode=="Practice"?new[]{0}:new[]{0,1})
        foreach(var pulse in new[]{true,false})
        foreach(var target in new[]{1,9,100})
        {
            var m=new HarmonyArenaManager.Match {Mode=mode,Begun=true,Until=now.AddMinutes(2),Turn=seat,
                PreviousElement="Earth",Shield=7,EnemyShield=2};
            m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Fire","Air"},Role="Defender",Pets=new Guid[2]});
            if(mode!="Practice")
                m.Players.Add(new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Water","Earth","Ether"},Role="Attacker",Pets=new Guid[3]});
            bool reversed=mode=="Duel" && seat==1;
            if(reversed) m.Energy=target; else m.Target=target;
            if(mode=="Rescue") m.AssistedBy=m.Players[1-seat].Owner;
            if(mode=="Restore" && seat==1) m.LightCasters.Add(m.Players[0].Owner);
            var boost=m.AssistedBy;
            var preview=HarmonyArenaManager.HitPreview(m,seat,pulse,now);
            Assert.NotNull(preview);
            Assert.Null(HarmonyArenaManager.HitPreview(m,1-seat,pulse,now));
            Assert.Null(HarmonyArenaManager.HitPreview(m,seat,pulse,m.Until));
            Assert.Equal(7,m.Shield);
            Assert.Equal(2,m.EnemyShield);
            Assert.Equal(boost,m.AssistedBy);
            if(mode=="Restore" && target==1)
                Assert.Equal(seat==1 && pulse?1:0,preview.Value);
            if(mode=="Duel" && target==100 && pulse)
                Assert.Equal(17,preview.Value);
            if(mode=="Rescue" && target==100 && pulse)
                Assert.Equal(seat==0?35:39,preview.Value);
            HarmonyArenaManager.Move(m,seat,pulse?(mode=="Restore"?"Love & Light":"Pulse"):"Guard",now);
            Assert.Equal(preview.Value,target-(reversed?m.Energy:m.Target));
        }
    }

    [Fact]
    public void ComboPreviewBelongsToTheCurrentTurnAndDoesNotSpendTheLastCharge()
    {
        var now=DateTime.UtcNow;
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true,Until=now.AddMinutes(1),PreviousElement="Fire"};
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Water","Air"},Pets=new Guid[2]});
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Earth","Fire","Ether"},Pets=new Guid[3]});
        Assert.Equal("Steam",HarmonyArenaManager.PulsePreview(m,0,now));
        Assert.Null(HarmonyArenaManager.PulsePreview(m,1,now));
        Assert.Null(HarmonyArenaManager.PulsePreview(m,0,m.Until));
        m.Mode="Duel";
        Assert.Null(HarmonyArenaManager.PulsePreview(m,0,now));
        m.Mode="Rescue";
        m.Charged.UnionWith(new[]{"Air","Fire","Earth","Ether"});
        Assert.Equal("Cosmic",HarmonyArenaManager.PulsePreview(m,0,now));
        Assert.Equal(43,HarmonyArenaManager.HitPreview(m,0,true,now).Value);
        Assert.Equal(4,m.Charged.Count);
        Assert.False(m.CosmicUsed);
        HarmonyArenaManager.Move(m,0,"Pulse");
        Assert.True(m.CosmicUsed);
        Assert.Contains("Cosmic",m.Message);
        Assert.Equal("Nature",HarmonyArenaManager.PulsePreview(m,1,now));
        m.Finished=true;
        Assert.Null(HarmonyArenaManager.PulsePreview(m,1,now));
    }

    [Theory]
    [InlineData("Air","Water","Storm")]
    [InlineData("Shadow","Light","Eclipse")]
    [InlineData("Water","Fire","Steam")]
    public void ProjectionUsesPulsePairsAcrossDefensiveTurns(string first,string second,string name)
    {
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true};
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{first}});
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Crystal"},Role="Healer"});
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{second}});
        HarmonyArenaManager.Move(m,0,"Pulse");
        Assert.Equal(81,m.Target);
        HarmonyArenaManager.Move(m,1,"Guard");
        Assert.Equal(76,m.Target);
        HarmonyArenaManager.Move(m,2,"Pulse");
        Assert.Contains(name,m.Message);
        Assert.DoesNotContain("Cosmic",m.Message);
        Assert.Equal(49,m.Target);
    }

    [Fact]
    public void DefaultDefenderAddsFiveToGuardWithoutConsumingStorm()
    {
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true};
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Air"}});
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Crystal"}});
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Water"}});
        Assert.Equal("Defender",m.Players[1].Role);
        HarmonyArenaManager.Move(m,0,"Pulse");
        HarmonyArenaManager.Move(m,1,"Guard");
        Assert.Equal(71,m.Target);
        HarmonyArenaManager.Move(m,2,"Pulse");
        Assert.Contains("Storm",m.Message);
        Assert.Equal(44,m.Target);
    }

    [Fact]
    public void ProjectionUsesFiveDistinctElementsAcrossReloadOnlyOnce()
    {
        var m=new HarmonyArenaManager.Match {Mode="Rescue",Begun=true};
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Fire","Earth","Ether"},Pets=new Guid[3]});
        m.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Air","Water"},Pets=new Guid[2]});
        HarmonyArenaManager.Move(m,0,"Pulse");
        HarmonyArenaManager.Move(m,1,"Pulse");
        HarmonyArenaManager.Move(m,0,"Switch");
        Assert.Contains("Try Water, Ether",m.Message);
        HarmonyArenaManager.Move(m,1,"Switch");
        HarmonyArenaManager.Move(m,0,"Switch");
        Assert.Contains("Cosmic ready",m.Message);
        m=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
        Assert.NotNull(m);
        HarmonyArenaManager.Move(m,1,"Pulse");
        Assert.Equal(19,m.Target);
        Assert.True(m.CosmicUsed);
        Assert.Contains("Cosmic",m.Message);
        HarmonyArenaManager.Move(m,0,"Pulse");
        Assert.True(m.Finished);
        Assert.DoesNotContain("Cosmic",m.Message);
    }

    [Fact]
    public void ProjectionUsesEvolutionAndNeverDrainsPastZero()
    {
        var match=new HarmonyArenaManager.Match {Mode="Practice",Begun=true};
        match.Players.Add(new HarmonyArenaManager.Side {Elements=new[]{"Fire"},Evolutions=new[]{"Inferno"}});
        HarmonyArenaManager.Move(match,0,"Pulse");
        Assert.Equal(78,match.Target);
        match.Target=1;
        HarmonyArenaManager.Move(match,0,"Pulse");
        Assert.True(match.Finished);
        Assert.Equal(0,match.Target);
        var pet=new Pet {Level=99};
        PetProgress.Award(pet,500);
        Assert.Equal("Ascended",PetProgress.Stage(pet.Level));
        Assert.Equal(100,pet.Level);
    }

    [Fact]
    public void CrossTimeLateGuideJoinsWithoutReplayingOrResettingThePuzzle()
    {
        var keeper=Guid.NewGuid();
        var guide=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var gate=new CrossTimeManager.Gate {Keeper=keeper,Stage="Defence",Revision=4,Until=now.AddMinutes(5)};
        var join=new CrossTimeCommand {Action="Join",SessionId=Guid.NewGuid(),OperationId=Guid.NewGuid()};
        var result=CrossTimeManager.Apply(gate,guide,join,null,now);
        Assert.Equal("Defence",result.Stage);
        Assert.Equal("Guide",result.Role);
        Assert.Contains("Defend",result.Actions);
        Assert.Equal(5,CrossTimeManager.Apply(gate,guide,join,null,now).Revision);
        join.OperationId=Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,Guid.NewGuid(),join,null,now));
        Assert.Equal(guide,gate.Guide);
        join.Action="Defend";
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,guide,join,null,now));
        join.Action="Join";
        gate.Guide=Guid.Empty;
        gate.Stage="Buried";
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,guide,join,null,now));
        gate.Stage="Flood";
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,guide,join,null,now.AddHours(1)));
    }

    [Fact]
    public void CrossTimeDoesNotExposeLocationOrAllowExpiredTurns()
    {
        var gate=new CrossTimeManager.Gate();
        var actor=Guid.NewGuid();
        var park=new PlaceVisitRecord { Id=Guid.NewGuid(), PlaceId="private-park-id", Category="Park" };
        var cmd=new CrossTimeCommand { SessionId=Guid.NewGuid(), Action="Open", OperationId=Guid.NewGuid(), VisitId=park.Id };
        var now=DateTime.UtcNow;
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,actor,cmd,null,now));
        var view=CrossTimeManager.Apply(gate,actor,cmd,park,now);
        var json=Newtonsoft.Json.JsonConvert.SerializeObject(view);
        Assert.DoesNotContain(park.PlaceId,json);
        Assert.DoesNotContain(actor.ToString(),json);
        Assert.DoesNotContain(park.Id.ToString(),json);
        cmd.Revision=view.Revision;
        cmd.Action="Align";
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,actor,cmd,park,now));
        cmd.OperationId=Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,actor,cmd,park,now.AddMinutes(20)));
        cmd.Action="Read";
        Assert.Equal("Expired",CrossTimeManager.Apply(gate,actor,cmd,null,now.AddMinutes(20)).Stage);
    }

    [Fact]
    public void CrossTimeRolesReplaysAndDelayedDiscovery()
    {
        var keeper=Guid.NewGuid();
        var guide=Guid.NewGuid();
        var session=Guid.NewGuid();
        var gate=new CrossTimeManager.Gate();
        var now=DateTime.UtcNow;
        var park=new PlaceVisitRecord { Id=Guid.NewGuid(), PlaceId="park", Category="Park" };
        CrossTimeCommand Command(string action) => new CrossTimeCommand {
            SessionId=session, OperationId=Guid.NewGuid(), Action=action, Revision=gate.Revision, VisitId=park.Id };
        CrossTimeView Turn(Guid actor,string action) => CrossTimeManager.Apply(gate,actor,Command(action),park,now);
        Turn(keeper,"Open");
        Assert.Throws<InvalidOperationException>(()=>Turn(guide,"Read"));
        var stale=Command("Align");
        Turn(guide,"Join");
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,keeper,stale,park,now));
        Assert.Throws<InvalidOperationException>(()=>Turn(Guid.NewGuid(),"Join"));
        Assert.Throws<InvalidOperationException>(()=>Turn(guide,"Align"));
        Turn(keeper,"Ready");
        Turn(keeper,"Align");
        Turn(guide,"Divert");
        Turn(keeper,"Power");
        Turn(keeper,"TreeHelp");
        Assert.False(Turn(guide,"Read").FernMemory);
        Assert.True(Turn(keeper,"Lift").FernMemory);
        Assert.True(Turn(guide,"Read").FernMemory);
        Turn(guide,"Forge");
        Turn(guide,"Bury");
        now=now.AddDays(5);
        park.PlaceId="wrong";
        Assert.Throws<InvalidOperationException>(()=>Turn(keeper,"Unearth"));
        park.PlaceId="park";
        var claim=Command("Unearth");
        var first=CrossTimeManager.Apply(gate,keeper,claim,park,now);
        Assert.True(first.HasBlueprint);
        Assert.Equal(first.Revision,CrossTimeManager.Apply(gate,keeper,claim,null,now).Revision);
        Assert.True(Turn(guide,"Read").Bloomed);
        Assert.Throws<InvalidOperationException>(()=>Turn(guide,"FindKey"));
        park.Category="Forest";
        Assert.Throws<InvalidOperationException>(()=>Turn(keeper,"FindKey"));
        park.Category="Park";
        Assert.True(Turn(keeper,"FindKey").KeyCollected);
        Assert.Throws<InvalidOperationException>(()=>Turn(keeper,"FindKey"));
        Assert.Throws<InvalidOperationException>(()=>Turn(keeper,"Unearth"));
    }

    [Fact]
    public void WarmthCountsOnlyConsecutiveChecks()
    {
        var now = DateTime.UtcNow;
        var nest = new PetNest { ReadyUtc = now.AddMinutes(10) };
        nest.Warm(now);
        nest.Warm(now.AddSeconds(30));
        nest.Warm(now.AddSeconds(30));
        nest.Warm(now.AddMinutes(5));
        nest.ReadyUtc.Should().Be(now.AddSeconds(570));
    }

    [Fact]
    public void FernsSeedGrowsOncePerDayAndStopsAtTheFlower()
    {
        var day=new DateTime(2026,12,24,23,59,0,DateTimeKind.Utc);
        var first=CrossTimeManager.TendSeed(null,day);
        Assert.Equal("1|2026-12-24",first);
        Assert.Equal(first,CrossTimeManager.TendSeed(first,day.AddSeconds(30)));
        Assert.Equal(first,CrossTimeManager.TendSeed(first,day.AddDays(-3)));
        var second=CrossTimeManager.TendSeed(first,day.AddMinutes(2));
        Assert.Equal(2,CrossTimeManager.ReadSeed(second).Days);
        // Missing a week never sets the seed back.
        var flower=CrossTimeManager.TendSeed(second,day.AddDays(9));
        Assert.Equal(CrossTimeManager.SeedGoal,CrossTimeManager.ReadSeed(flower).Days);
        Assert.Equal(flower,CrossTimeManager.TendSeed(flower,day.AddDays(20)));
        foreach(var bad in new[]{null,"","x","9|2026-12-24","2|soon","-1|2026-12-24"})
            Assert.Equal(0,CrossTimeManager.ReadSeed(bad).Days);
    }

    [Fact]
    public void ExpeditionReceiptKeepsTheExactEggUntilAnotherAction()
    {
        var progress=new PetProgress();
        var egg=new Egg { Id=Guid.NewGuid(),Name="Fire Egg" };
        progress.RecordEggReward(egg);
        var json=Newtonsoft.Json.JsonConvert.SerializeObject(progress);
        var copy=Newtonsoft.Json.JsonConvert.DeserializeObject<PetProgress>(json);
        Assert.Equal(egg.Id,copy.FoundEggId);
        Assert.Equal(egg.Name,copy.FoundEgg);
        copy.RecordEggReward(null);
        Assert.Null(copy.FoundEggId);
        Assert.Null(copy.FoundEgg);
        Assert.Null(Newtonsoft.Json.JsonConvert.DeserializeObject<PetProgress>(
            @"{""FoundEgg"":""Fire Egg""}").FoundEggId);
    }

    [Fact]
    public void ExpeditionEggsAreOccasionalAndNeedRoom()
    {
        var actor=Guid.NewGuid();
        var pet=Guid.NewGuid();
        var now=DateTime.UtcNow;
        var none=new System.Collections.Generic.List<Egg>();
        int found=Enumerable.Range(0,2000).Count(i=>EggsManager.ExpeditionEgg(actor,pet,now.AddTicks(-i),none,now)!=null);
        Assert.InRange(found,380,620);
        var due=Enumerable.Range(0,2000).Select(i=>now.AddTicks(-i))
            .First(t=>EggsManager.ExpeditionEgg(actor,pet,t,none,now)!=null);
        var egg=EggsManager.ExpeditionEgg(actor,pet,due,none,now);
        Assert.Equal(egg.Id,EggsManager.ExpeditionEgg(actor,pet,due,none,now).Id);
        Assert.False(egg.Nest.Stored);
        var busy=Enumerable.Range(0,3).Select(_=>new Egg {Id=Guid.NewGuid(),DiscoveredAt=now.AddDays(-2),
            Nest=new PetNest()}).ToList();
        Assert.Null(EggsManager.ExpeditionEgg(actor,pet,due,busy,now));
        busy.Add(new Egg {Id=Guid.NewGuid(),IsHatched=true,DiscoveredAt=now.AddDays(-2),Nest=new PetNest()});
        Assert.True(EggsManager.ExpeditionEgg(actor,pet,due,busy,now).Nest.Stored);
    }

    [Fact]
    public async Task ShooterHostCreditsConfirmedDeathsOnceAcrossReloads()
    {
        var actor=Guid.NewGuid();
        var friend=Guid.NewGuid();
        var enemy=Guid.NewGuid();
        var stored=new Dictionary<Guid,IHolon>();
        var dna=CreateDna(HyperDriveModes.V2);
        var providers=new ProviderManager(null,dna);
        var provider=CreateQueryableProvider(ProviderType.IPFSOASIS,"shooter-round");
        provider.Setup(x=>x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        MessagingQueryProviderDouble.Attach(provider,()=>stored.Values);
        MessagingQueryProviderDouble.AttachConditionalStore(provider,stored);
        providers.RegisterProvider(provider.Object).Should().BeTrue();
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        var settings=new HolonManager(null,dna,providers);
        var end=new DateTimeOffset(2026,12,20,0,0,0,TimeSpan.Zero);
        var at=end.AddTicks(-1);
        var seats=new Dictionary<int,CompetitionManager.ShooterSeat>{
            [0]=new(actor,Guid.Empty,1),[1]=new(friend,Guid.Empty,1),[2]=new(enemy,Guid.Empty,2)};
        var kill=new CompetitionManager.ShooterDeath(Guid.NewGuid(),0,null,"guardian",at);
        var frag=new CompetitionManager.ShooterDeath(Guid.NewGuid(),0,2,null,at);
        var deaths=new[]{kill,frag,kill,frag,frag with {Life=Guid.NewGuid(),Victim=0},
            frag with {Life=Guid.NewGuid(),Victim=1},kill with {Life=Guid.NewGuid(),Killer=null}};
        foreach(var game in new[]{CompetitionManager.CombatGame.ODoom,CompetitionManager.CombatGame.OQuake})
        {
            var round=new CompetitionManager.ShooterRound(Guid.NewGuid(),game,end.AddMinutes(-1),end,seats,deaths,true,false);
            void Reject(CompetitionManager.ShooterRound bad)=>Assert.Throws<InvalidOperationException>(()=>
                CompetitionManager.AdjudicateShooter(bad,end));
            Reject(round with {Replay=true});
            Reject(round with {Ranked=false});
            Reject(round with {Game=CompetitionManager.CombatGame.OurWorld});
            Reject(round with {Deaths=new[]{kill,kill with {Killer=2}}});
            Reject(round with {Deaths=new[]{frag with {Victim=99}}});
            Reject(round with {Deaths=new[]{frag with {At=end}}});
            Reject(round with {Deaths=new[]{frag with {Monster="guardian"}}});
            var result=await CompetitionManager.ForData(settings).RecordShooterRoundAsync(round);
            Assert.False(result.IsError,result.Message);
            Assert.Equal(2,result.Result.Credits.Length);
            var retry=await CompetitionManager.ForData(settings).RecordShooterRoundAsync(
                round with {Deaths=deaths.Reverse().ToArray()});
            Assert.False(retry.IsError,retry.Message);
        }
        var read=await CompetitionManager.ForData(new HolonManager(null,dna,providers)).CombatWeekAsync(actor,at.UtcDateTime);
        Assert.False(read.IsError,read.Message);
        foreach(var row in read.Result.Standings)
            Assert.Equal(row.Clan || row.Game=="OurWorld" ? 0 : 1,row.Best);
        var reset=await CompetitionManager.ForData(settings).CombatWeekAsync(actor,end.UtcDateTime);
        Assert.All(reset.Result.Standings,row=>Assert.Equal(0,row.Competitors));
        var teammate=await CompetitionManager.ForData(settings).CombatWeekAsync(friend,at.UtcDateTime);
        Assert.All(teammate.Result.Standings,row=>Assert.Equal(0,row.Best));
    }

    [Fact]
    public async Task EggRegistrationRetriesAgainstTheWinningProviderRevision()
    {
        var actor=Guid.NewGuid();
        var friend=Guid.NewGuid();
        var stored=new Dictionary<Guid,IHolon>();
        var dna=CreateDna(HyperDriveModes.V2);
        var providers=new ProviderManager(null,dna);
        var provider=CreateQueryableProvider(ProviderType.IPFSOASIS,"egg-registration-conflict");
        provider.Setup(x=>x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        MessagingQueryProviderDouble.Attach(provider,()=>stored.Values);
        MessagingQueryProviderDouble.AttachConditionalStore(provider,stored);
        providers.RegisterProvider(provider.Object).Should().BeTrue();
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        var settings=new HolonManager(null,dna,providers);
        var now=DateTime.UtcNow;
        var game=new Tournament{CreatedBy=actor,Name="Two explorers",CompetitionType=CompetitionType.EggCollection,
            MaxParticipants=2,Status=TournamentStatus.Registration,RegistrationStart=now.AddHours(-1),
            RegistrationEnd=now.AddMinutes(5),StartDate=now.AddMinutes(10),EndDate=now.AddHours(1)};
        Assert.False((await CompetitionManager.ForData(settings).SaveTournamentAsync(game)).IsError);
        int attempts=0;
        var result=await settings.UpdateEggCatalogRecordAsync(actor,current=>{
            var games=Newtonsoft.Json.JsonConvert.DeserializeObject<List<Tournament>>(current["entries"].ToString());
            if(++attempts==1)
            {
                // A second service commits between the authority read and conditional write.
                var catalog=stored.Values.Single(row=>HolonManager.IsSettingsRecordWrittenBySystem(
                    row,Guid.Empty,"tournaments:EggCollection"));
                var other=StoredRecordJson.DeserializeStored<Holon>(StoredRecordJson.Serialize(catalog));
                CompetitionManager.JoinEggEvent(new List<Tournament>{game},game.Id,friend,now);
                other.MetaData["entries"]=Newtonsoft.Json.JsonConvert.SerializeObject(new[]{game});
                CosmicConcurrency.SetProviderRevisionId(other,ProviderType.IPFSOASIS,Guid.NewGuid());
                stored[other.Id]=other;
            }
            CompetitionManager.JoinEggEvent(games,game.Id,actor,now);
            return (games,Newtonsoft.Json.JsonConvert.SerializeObject(games));
        });
        Assert.False(result.IsError,result.Message);
        Assert.Equal(2,attempts);
        var saved=await CompetitionManager.ForData(settings).LoadActiveTournamentRecordsAsync(CompetitionType.EggCollection);
        Assert.False(saved.IsError,saved.Message);
        Assert.Equal(new[]{friend,actor},saved.Result.Single(t=>t.Id==game.Id).Participants.Select(p=>p.AvatarId).ToArray());
    }

    [Fact]
    public async Task WaitingGuestsCanWithdrawWithoutCancellingTheHostInvitation()
    {
        var host=Guid.NewGuid();
        var guest=Guid.NewGuid();
        var teammate=Guid.NewGuid();
        var id=Guid.NewGuid();
        var match=new HarmonyArenaManager.Match {Mode="Rescue",Revision=3,Until=DateTime.UtcNow.AddMinutes(10)};
        var joined=Guid.NewGuid();
        match.Receipts[joined]=guest+"|Join|3|";
        foreach(var actor in new[]{host,guest,teammate})
            match.Players.Add(new HarmonyArenaManager.Side{Owner=actor,Pets=new[]{Guid.NewGuid()},Elements=new[]{"Water"}});
        var row=new STARNETHolon(HolonType.GameSession){Id=id,CreatedByAvatarId=host,MetaData=new Dictionary<string,object>{
            [OwnedRecordTypes.EntityTypeKey]=OwnedRecordTypes.HarmonyArena,
            [HarmonyArenaManager.Key]=Newtonsoft.Json.JsonConvert.SerializeObject(match)}};
        CosmicConcurrency.SetProviderRevisionId(row,ProviderType.IPFSOASIS,Guid.NewGuid());
        var stored=new Dictionary<Guid,IHolon>{{id,row}};
        var dna=CreateDna(HyperDriveModes.V2);
        var providers=new ProviderManager(null,dna);
        var provider=CreateQueryableProvider(ProviderType.IPFSOASIS,"arena-withdraw");
        provider.Setup(x=>x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        MessagingQueryProviderDouble.Attach(provider,()=>stored.Values);
        MessagingQueryProviderDouble.AttachConditionalStore(provider,stored);
        providers.RegisterProvider(provider.Object).Should().BeTrue();
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        Task<OASISResult<ArenaView>> Turn(Guid actor,string action,Guid op)=>
            HarmonyArenaManager.PlayWithStoreAsync(actor,new ArenaCommand{
                SessionId=id,OperationId=op,Action=action,Revision=3},new HolonManager(null,dna,providers));
        // A missed visit and an unavailable service must both leave the same turn playable.
        var begin=new ArenaCommand{SessionId=id,OperationId=Guid.NewGuid(),Action="Begin",Revision=3};
        foreach(string failure in new[]{"outage","timeout","warning","missing","expired","future"})
        {
            bool outage=failure is "outage" or "timeout" or "warning";
            var firstFix=new PlaceVisitRecord{Category="Park",VisitedUtc=DateTime.UtcNow};
            var result=await HarmonyArenaManager.PlayWithStoreAsync(host,begin,new HolonManager(null,dna,providers),
                owner=>{
                    bool second=owner==teammate;
                    if(second && failure=="timeout") throw new TimeoutException();
                    // Simulate a slow second lookup without sleeping in the test.
                    if(second && failure=="expired") firstFix.VisitedUtc=DateTime.UtcNow.AddSeconds(-91);
                    if(second && failure=="future") firstFix.VisitedUtc=DateTime.UtcNow.AddMinutes(2);
                    return Task.FromResult(new OASISResult<List<PlaceVisitRecord>>{
                        IsError=second && failure=="outage",IsWarning=second && failure=="warning",
                        Result=second && failure=="missing" ? new() :
                            new(){second ? new PlaceVisitRecord{Category="Park",VisitedUtc=DateTime.UtcNow}:firstFix}
                    });
                });
            Assert.True(result.IsError);
            Assert.Equal(outage?"ARENA_VISITS_UNAVAILABLE":"ARENA_NATURE_REQUIRED",result.ErrorCode);
            Assert.DoesNotContain(teammate.ToString(),result.Message);
            Assert.Null(result.Result);
            Assert.Equal(3,(await Turn(host,"Read",Guid.NewGuid())).Result.Revision);
        }
        // Lost reply after saving a seat, before the avatar settings write.
        var bookmarks=new HolonManager(null,dna,providers);
        var newer=Guid.NewGuid();
        Assert.True(await HarmonyArenaManager.RememberTeamAsync(bookmarks,guest,newer));
        Assert.True((await Turn(teammate,"Join",joined)).IsError);
        Assert.False((await Turn(teammate,"Read",joined)).IsError);
        Assert.Equal(Guid.Empty,await HarmonyArenaManager.LastTeamAsync(bookmarks,teammate));
        for(int attempt=0;attempt<2;attempt++)
        {
            var recovered=await Turn(guest,attempt==0?"Read":"Join",joined);
            Assert.False(recovered.IsError,recovered.Message);
            Assert.Equal(3,recovered.Result.Heroes);
            Assert.Equal(3,recovered.Result.Revision);
            var history=await bookmarks.ReadAllSettingsFromWriteAuthorityAsync(guest,"HarmonyArena");
            Assert.Equal(new[]{newer,id},HarmonyArenaManager.RecentTeams(history.Result).ToArray());
        }
        var full=Enumerable.Range(0,HarmonyArenaManager.TeamHistoryLimit).Select(_=>Guid.NewGuid()).ToArray();
        foreach(var other in full.Take(4)) Assert.True(await HarmonyArenaManager.RememberTeamAsync(bookmarks,guest,other));
        var overflow=await bookmarks.ReadAllSettingsFromWriteAuthorityAsync(guest,"HarmonyArena");
        Assert.Equal(full.Take(4).Reverse().ToArray(),HarmonyArenaManager.RecentTeams(overflow.Result).ToArray());
        Assert.Contains(id,HarmonyArenaManager.SavedTeams(overflow.Result));
        var resumed=await Turn(guest,"Resume",Guid.NewGuid());
        Assert.False(resumed.IsError,resumed.Message);
        Assert.Equal(id,resumed.Result.SessionId);
        foreach(var other in full.Skip(4)) Assert.True(await HarmonyArenaManager.RememberTeamAsync(bookmarks,guest,other));
        var crowded=await Turn(guest,"Read",joined);
        Assert.Contains("Keep the code",crowded.Result.Message);
        var retained=await bookmarks.ReadAllSettingsFromWriteAuthorityAsync(guest,"HarmonyArena");
        Assert.Equal(full.Reverse().Take(4).ToArray(),HarmonyArenaManager.RecentTeams(retained.Result).ToArray());
        Assert.Equal(full.Reverse().ToArray(),HarmonyArenaManager.SavedTeams(retained.Result).ToArray());
        Assert.Contains("Withdraw",(await Turn(guest,"Read",Guid.NewGuid())).Result.Choices);
        Assert.True((await Turn(host,"Withdraw",Guid.NewGuid())).IsError);
        Assert.True((await Turn(guest,"Leave",Guid.NewGuid())).IsError);
        var receipt=Guid.NewGuid();
        for(int attempt=0;attempt<2;attempt++)
        {
            var left=await Turn(guest,"Withdraw",receipt);
            Assert.False(left.IsError,left.Message);
            Assert.Equal("Withdrawn",left.Result.Mode);
            Assert.Equal(4,left.Result.Revision);
            Assert.Null(left.Result.Species);
            Assert.Empty(left.Result.Choices);
        }
        var recoveredExit=await Turn(guest,"Read",receipt);
        Assert.False(recoveredExit.IsError,recoveredExit.Message);
        Assert.Equal("Withdrawn",recoveredExit.Result.Mode);
        Assert.Equal(4,recoveredExit.Result.Revision);
        Assert.Null(recoveredExit.Result.Species);
        Assert.Empty(recoveredExit.Result.Choices);
        Assert.True((await Turn(Guid.NewGuid(),"Read",receipt)).IsError);
        Assert.True((await HarmonyArenaManager.PlayWithStoreAsync(guest,new ArenaCommand{
            SessionId=id,OperationId=receipt,Action="Read",Revision=2},bookmarks)).IsError);
        Assert.True((await Turn(guest,"Read",Guid.NewGuid())).IsError);
        Assert.True((await Turn(guest,"Join",joined)).IsError);
        Assert.True((await Turn(teammate,"Withdraw",receipt)).IsError);
        var lobby=(await Turn(host,"Read",Guid.NewGuid())).Result;
        Assert.False(lobby.Finished);
        Assert.Equal(2,lobby.Heroes);
        Assert.Contains("Light Boss",lobby.Choices);
        var current=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(
            stored[id].MetaData[HarmonyArenaManager.Key].ToString()!)!;
        current.Players.Add(match.Players[1]);
        current.Revision++;
        stored[id].MetaData[HarmonyArenaManager.Key]=Newtonsoft.Json.JsonConvert.SerializeObject(current);
        var again=(await Turn(guest,"Withdraw",receipt)).Result;
        Assert.Equal(3,(await Turn(guest,"Read",receipt)).Result.Heroes);
        Assert.Equal(3,again.Heroes);
        Assert.False(again.Finished);
        // The same operation can now start the refreshed team once and only once.
        begin.Revision=current.Revision;
        int checks=0;
        for(int attempt=0;attempt<2;attempt++)
        {
            var started=await HarmonyArenaManager.PlayWithStoreAsync(host,begin,bookmarks,owner=>{
                checks++;
                return Task.FromResult(new OASISResult<List<PlaceVisitRecord>>{Result=new(){
                    new PlaceVisitRecord{Id=Guid.NewGuid(),Category="Park",VisitedUtc=DateTime.UtcNow.AddHours(-1),
                        LastPresenceUtc=DateTime.UtcNow.AddSeconds(-5)}
                }});
            });
            Assert.False(started.IsError,started.Message);
            Assert.Equal(current.Revision+1,started.Result.Revision);
            Assert.Contains("Pulse",started.Result.Choices);
            Assert.Equal(3,checks);
        }
    }

    [Fact]
    public async Task SimultaneousArenaExitsKeepOneReceiptAndRefreshBothPlayers()
    {
        var host=Guid.NewGuid();
        var friend=Guid.NewGuid();
        var id=Guid.NewGuid();
        var match=new HarmonyArenaManager.Match {Mode="Duel",Begun=true,Revision=3,Until=DateTime.UtcNow.AddMinutes(10)};
        foreach(var owner in new[]{host,friend})
            match.Players.Add(new HarmonyArenaManager.Side {Owner=owner,Pets=new[]{Guid.NewGuid()},Elements=new[]{"Water"}});
        match.Players[0].Species=new[]{"Dragon"};
        match.Players[1].Species=new[]{"Fox","Owl"};
        match.Players[1].Pets=new[]{Guid.NewGuid(),Guid.NewGuid()};
        match.Players[1].Elements=new[]{"Water","Air"};
        match.Players[1].Levels=new[]{4,5};
        match.Players[1].Active=1;
        var row=new STARNETHolon(HolonType.GameSession) {Id=id,CreatedByAvatarId=host,
            MetaData=new Dictionary<string,object>{
                [OwnedRecordTypes.EntityTypeKey]=OwnedRecordTypes.HarmonyArena,
                [HarmonyArenaManager.Key]=Newtonsoft.Json.JsonConvert.SerializeObject(match)}};
        CosmicConcurrency.SetProviderRevisionId(row,ProviderType.IPFSOASIS,Guid.NewGuid());
        var stored=new Dictionary<Guid,IHolon>{{id,row}};
        var snapshot=StoredRecordJson.Serialize(row);
        var dna=CreateDna(HyperDriveModes.V2);
        var providers=new ProviderManager(null,dna);
        var provider=CreateQueryableProvider(ProviderType.IPFSOASIS,"arena-exit-race");
        provider.Setup(x=>x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        MessagingQueryProviderDouble.Attach(provider,()=>stored.Values);
        MessagingQueryProviderDouble.AttachConditionalStore(provider,stored);
        providers.RegisterProvider(provider.Object).Should().BeTrue();
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        Task<OASISResult<ArenaView>> Turn(Guid actor,string action,Guid operation)=>
            HarmonyArenaManager.PlayWithStoreAsync(actor,new ArenaCommand{
                SessionId=id,OperationId=operation,Action=action,Revision=3},new HolonManager(null,dna,providers));
        var hostBoard=(await Turn(host,"Read",Guid.NewGuid())).Result;
        Assert.Equal("Owl",hostBoard.Opponents.Single(p=>p.Active).Species);
        Assert.Equal(5,hostBoard.Opponents.Single(p=>p.Active).Level);
        var friendBoard=(await Turn(friend,"Read",Guid.NewGuid())).Result;
        Assert.Equal("Dragon",Assert.Single(friendBoard.Opponents).Species);
        Assert.True((await Turn(Guid.NewGuid(),"Read",Guid.NewGuid())).IsError);
        string payload=Newtonsoft.Json.JsonConvert.SerializeObject(hostBoard);
        Assert.DoesNotContain(friend.ToString(),payload);
        foreach(var pet in match.Players[1].Pets) Assert.DoesNotContain(pet.ToString(),payload);
        Assert.Null(HarmonyArenaManager.OpposingTeam(match,0,match.Until));
        Assert.Null(hostBoard.RescueTeam);
        match.Mode="Restore";
        match.Turn=1;
        match.LightCasters.Add(host);
        var seats=HarmonyArenaManager.RescueTeam(match,0,match.Until.AddSeconds(-1));
        Assert.True(seats[0].You && seats[0].CastLight && !seats[0].TakingTurn);
        Assert.True(!seats[1].You && !seats[1].CastLight && seats[1].TakingTurn);
        Assert.Equal("Air",seats[1].Element);
        var projection=Newtonsoft.Json.JsonConvert.SerializeObject(seats);
        Assert.DoesNotContain(host.ToString(),projection);
        Assert.DoesNotContain(friend.ToString(),projection);
        foreach(var pet in match.Players.SelectMany(p=>p.Pets)) Assert.DoesNotContain(pet.ToString(),projection);
        Assert.Null(HarmonyArenaManager.RescueTeam(match,0,match.Until));
        Assert.Null(HarmonyArenaManager.RescueTeam(match,2,match.Until.AddSeconds(-1)));
        var first=Guid.NewGuid();
        var left=await Turn(friend,"Leave",first);
        Assert.False(left.IsError,left.Message);
        Assert.Null(left.Result.Opponents);
        bool stale=true;
        provider.Setup(x=>x.LoadHolonAsync(id,It.IsAny<bool>(),It.IsAny<bool>(),It.IsAny<int>(),
            It.IsAny<bool>(),It.IsAny<bool>(),It.IsAny<int>())).ReturnsAsync(()=>{
                var current=stale ? StoredRecordJson.DeserializeStored<Holon>(snapshot) : stored[id];
                stale=false;
                return new OASISResult<IHolon>(current){IsLoaded=true};
            });
        var race=await Turn(host,"Leave",Guid.NewGuid());
        Assert.True(race.IsError);
        Assert.Contains("Refresh",race.Message);
        Assert.Equal(2,provider.Invocations.Count(v=>v.Method.Name=="ExecuteConditionalHolonWriteAsync"));
        Assert.False(stale);
        foreach(var actor in new[]{host,friend})
        {
            var refreshed=await Turn(actor,"Read",Guid.NewGuid());
            Assert.False(refreshed.IsError,refreshed.Message);
            Assert.True(refreshed.Result.Finished);
            Assert.Equal(4,refreshed.Result.Revision);
            Assert.Empty(refreshed.Result.Choices);
        }
        Assert.True((await Turn(Guid.NewGuid(),"Read",Guid.NewGuid())).IsError);
        Assert.Equal(4,(await Turn(friend,"Leave",first)).Result.Revision);
        var saved=Newtonsoft.Json.JsonConvert.DeserializeObject<HarmonyArenaManager.Match>(
            stored[id].MetaData[HarmonyArenaManager.Key].ToString()!);
        Assert.Equal(first,Assert.Single(saved!.Receipts.Keys));
        // Simulate a completed duel with a lost acknowledgement for just the host.
        saved.Abandoned=false;
        saved.CompletedUtc=DateTime.UtcNow;
        saved.Round=3;
        saved.Target=0;
        saved.Celebrated.Add(host);
        saved.RewardMessages[host]="Personal reward";
        stored[id].MetaData[HarmonyArenaManager.Key]=Newtonsoft.Json.JsonConvert.SerializeObject(saved);
        var collected=(await Turn(host,"Read",Guid.NewGuid())).Result;
        var pending=(await Turn(friend,"Read",Guid.NewGuid())).Result;
        Assert.True(collected.Celebrated);
        Assert.Equal("Personal reward",collected.Message);
        Assert.False(pending.Celebrated);
        Assert.NotEqual("Personal reward",pending.Message);
    }

    [Fact]
    public void RelayParkRequiresARecentVisitToAReviewedPark()
    {
        var now=DateTime.UtcNow;
        var park=new PlaceVisitRecord {Id=Guid.NewGuid(),PlaceId="fern",Category="Park",VisitedUtc=now};
        Assert.True(CrossTimeManager.RelaySite(park,"oak; fern",now));
        Assert.False(CrossTimeManager.RelaySite(park,"fern-valley",now));
        Assert.False(CrossTimeManager.RelaySite(park,null,now));
        Assert.False(CrossTimeManager.RelaySite(park,"fern",now.AddSeconds(91)));
        park.Category="Shop";
        Assert.False(CrossTimeManager.RelaySite(park,"fern",now));
    }

    [Fact]
    public async Task HomeCapsulesSurviveReopeningWithAnotherManagerAndHideOtherPlayersPlans()
    {
        var keeper=Guid.NewGuid();
        var stranger=Guid.NewGuid();
        var stored=new Dictionary<Guid,IHolon>();
        var dna=CreateDna(HyperDriveModes.V2);
        var providers=new ProviderManager(null,dna);
        var provider=CreateQueryableProvider(ProviderType.IPFSOASIS,"home-plans");
        provider.Setup(x=>x.LoadHolonsForParentAsync(It.IsAny<Guid>(),HolonType.Portal,false,false,0,0,true,false,0))
            .ReturnsAsync((Guid parent,HolonType type,bool children,bool recursive,int depth,int current,bool keepGoing,bool providerChildren,int version)=>
                new OASISResult<IEnumerable<IHolon>>(stored.Values.Where(p=>p.ParentHolonId==parent && p.HolonType==type).ToList()){IsLoaded=true});
        provider.Setup(x=>x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        MessagingQueryProviderDouble.Attach(provider,()=>stored.Values);
        MessagingQueryProviderDouble.AttachConditionalStore(provider,stored);
        providers.RegisterProvider(provider.Object).Should().BeTrue();
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        var bags=new Dictionary<Guid,IAvatarDetail>();
        provider.Setup(x=>x.LoadAvatarDetailAsync(It.IsAny<Guid>(),0)).ReturnsAsync((Guid player,int version)=>
            new OASISResult<IAvatarDetail>(bags[player]){IsLoaded=true});
        provider.Setup(x=>x.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail detail)=>{
            bags[detail.Id]=detail;
            return new OASISResult<IAvatarDetail>(detail){IsSaved=true};
        });
        foreach(var actor in new[]{keeper,stranger}) bags[actor]=new AvatarDetail{Id=actor};
        Task<OASISResult<CrossTimeView>> Turn(Guid actor,Guid id,string action,int revision=0,Guid operation=default)=>
            CrossTimeManager.PlayWithStoreAsync(actor,new CrossTimeCommand{
                SessionId=id,OperationId=operation==Guid.Empty?Guid.NewGuid():operation,Action=action,Revision=revision},new HolonManager(null,dna,providers),new AvatarManager(null,dna,providers));
        var ids=new List<Guid>();
        for(int i=0;i<6;i++)
        {
            var actor=i==5?stranger:keeper;
            var id=Guid.NewGuid();
            if(actor==keeper) ids.Add(id);
            int revision=0;
            foreach(var step in new[]{"Sanctuary","Align","TreeHelp","Power","TreeHelp"})
            {
                var moved=await Turn(actor,id,step,revision);
                Assert.False(moved.IsError,step+" "+moved.Message);
                revision=moved.Result.Revision;
            }
            var lifted=await Turn(actor,id,"Lift",revision);
            Assert.False(lifted.IsError,"Lift "+lifted.Message);
            Assert.True(lifted.Result.FernMemory);
            var forged=await Turn(actor,id,"TreeHelp",lifted.Result.Revision);
            Assert.False(forged.IsError,"forged"+" "+forged.Message);
            var buried=await Turn(actor,id,"TreeHelp",forged.Result.Revision);
            Assert.False(buried.IsError,"buried"+" "+buried.Message);
            Assert.Equal("Buried",buried.Result.Stage);
        }
        Assert.Single(bags[keeper].Inventory.Where(item=>item.Name=="Fern the Stegosaurus"));
        var search=await Turn(keeper,Guid.Empty,"LocateHome");
        Assert.False(search.IsError,"search"+" "+search.Message);
        Assert.Equal("Buried",search.Result.Stage);
        Assert.Equal(ids.OrderBy(id=>id).ToArray(),search.Result.RecentRescues.Select(row=>row.SessionId).ToArray());
        var last=search.Result.RecentRescues.Last();
        var reopened=await Turn(keeper,last.SessionId,"Read");
        Assert.False(reopened.IsError,"reopened"+" "+reopened.Message);
        Assert.Equal("Keeper",reopened.Result.Role);
        Assert.Contains("Unearth",reopened.Result.Actions);
        Assert.True((await Turn(stranger,last.SessionId,"Read")).IsError);
        var bloom=await Turn(keeper,last.SessionId,"Unearth",reopened.Result.Revision);
        Assert.False(bloom.IsError,"Unearth "+bloom.Message);
        Assert.Equal("Bloom",bloom.Result.Stage);
        var operation=Guid.NewGuid();
        var found=await Turn(keeper,last.SessionId,"FindKey",bloom.Result.Revision,operation);
        Assert.False(found.IsError,"FindKey "+found.Message);
        Assert.True(found.Result.KeyCollected);
        var retry=await Turn(keeper,last.SessionId,"FindKey",bloom.Result.Revision,operation);
        Assert.False(retry.IsError,retry.Message);
        Assert.True(retry.Result.KeyCollected);
        Assert.Equal(found.Result.Revision,retry.Result.Revision);
        Assert.Equal(1,Assert.Single(bags[keeper].Inventory.Where(item=>item.Name=="Gold Key")).Quantity);
        Assert.Equal(1,Assert.Single(bags[keeper].Inventory.Where(item=>item.Name=="Spiral Workshop Blueprint")).Quantity);
        var story=await Turn(keeper,Guid.Empty,"Story");
        Assert.False(story.IsError,story.Message);
        Assert.True(story.Result.FernMemory);
        Assert.True(story.Result.GoldInBag);
        Assert.False(story.Result.GoldSpent);
        Assert.True(CrossTimeManager.CarriesKey(bags[keeper].Inventory,true));
        Assert.False(CrossTimeManager.CarriesKey(bags[stranger].Inventory,true));
        var remaining=await Turn(keeper,Guid.Empty,"LocateHome");
        Assert.Equal(4,remaining.Result.RecentRescues.Length);
        var inventory=new AvatarManager(null,dna,providers);
        var gold=bags[keeper].Inventory.Single(item=>item.Name=="Gold Key").Id;
        Assert.True((await inventory.ConsumeDoorKeyAsync(keeper,gold,1,"gold")).IsError);
        Assert.True(CrossTimeManager.CarriesKey(bags[keeper].Inventory,true));
        var silver=await inventory.AddItemToAvatarInventoryAsync(keeper,new InventoryItem{
            Name="Silver Key",GameSource="ODOOM",ItemType=InventoryItemType.KeyItem,Quantity=1,Stack=false
        },operationId:Guid.NewGuid());
        Assert.False(silver.IsError,silver.Message);
        Assert.True((await inventory.ConsumeDoorKeyAsync(keeper,silver.Result.Id,1,"silver")).Result);
        Assert.True((await inventory.ConsumeDoorKeyAsync(keeper,gold,1,"gold")).Result);
        var finished=await Turn(keeper,Guid.Empty,"Story");
        Assert.False(finished.IsError,finished.Message);
        Assert.True(finished.Result.SilverSpent && finished.Result.GoldSpent);
        Assert.False(finished.Result.SilverInBag || finished.Result.GoldInBag);
        // Simulate a provider returning the Keeper's completed door receipts to another player.
        var originalBag=bags[stranger];
        bags[stranger]=bags[keeper];
        var wrongProfile=await Turn(stranger,Guid.Empty,"Story");
        Assert.True(wrongProfile.IsError);
        Assert.Null(wrongProfile.Result);
        var mismatchedInventory=new AvatarManager(null,dna,providers);
        var wrongBag=await mismatchedInventory.GetAvatarInventoryAsync(stranger);
        Assert.True(wrongBag.IsError);
        Assert.False(wrongBag.Result?.Any()==true);
        var wrongGrant=await mismatchedInventory.AddItemToAvatarInventoryAsync(stranger,new InventoryItem{
            Name="Misrouted test item",GameSource="Our World",ItemType=InventoryItemType.KeyItem,Quantity=1
        });
        Assert.True(wrongGrant.IsError);
        Assert.DoesNotContain(bags[keeper].Inventory,item=>item.Name=="Misrouted test item");
        bags[stranger]=originalBag;
        var strangerStory=await Turn(stranger,Guid.Empty,"Story");
        Assert.False(strangerStory.IsError,strangerStory.Message);
        Assert.False(strangerStory.Result.SilverSpent || strangerStory.Result.GoldSpent);
        var child=Guid.NewGuid();
        bags[child]=new AvatarDetail{Id=child};
        // A family reply is a fixed event, never a client-supplied recipient or message.
        const string links="OASIS_APPROVED_OAK_LINKS", adults="OASIS_RIFT_STORY_AVATARS";
        var priorLinks=Environment.GetEnvironmentVariable(links);
        var priorAdults=Environment.GetEnvironmentVariable(adults);
        try
        {
            Environment.SetEnvironmentVariable(adults,keeper.ToString());
            Environment.SetEnvironmentVariable(links,$"{child}={keeper}");
            var invited=await Turn(child,Guid.Empty,"Story");
            Assert.False(invited.IsError,invited.Message);
            Assert.True(invited.Result.OakInvitationReady);
            Assert.False(invited.Result.RiftStoryEnabled);
            var invitation=invited.Result.OakInvitationId!.Value;
            Assert.NotEqual(keeper,invitation);
            Assert.True((await Turn(child,invitation,"ReplyOak")).IsError);
            Assert.True((await Turn(child,Guid.Empty,"ReplyOak")).IsError);
            var childStore=new HolonManager(null,dna,providers);
            var rescue=await childStore.SaveSettingsConditionallyAsync(child,"CrossTimeStory",_ =>
                new OASISResult<Dictionary<string,object>> {Result=new(){{"fern","rescued"}}});
            Assert.True(rescue.Result,rescue.Message);
            for(int repeat=0;repeat<2;repeat++)
            {
                Assert.True((await Turn(child,Guid.Empty,"ReplyOak")).IsError);
                Assert.True((await Turn(child,Guid.NewGuid(),"ReplyOak")).IsError);
                var reply=await Turn(child,invitation,"ReplyOak");
                Assert.False(reply.IsError,reply.Message);
                Assert.True(reply.Result.OakReplySent);
                Assert.Equal(1,(await Turn(keeper,Guid.Empty,"Story")).Result.OakLeaves);
            }
            Environment.SetEnvironmentVariable(links,null);
            Assert.True((await Turn(child,invitation,"ReplyOak")).IsError);
            Assert.Null((await Turn(child,Guid.Empty,"Story")).Result.OakInvitationId);
            Assert.True((await Turn(child,Guid.Empty,"ReplyOak")).IsError);
            Assert.Equal(0,(await Turn(keeper,Guid.Empty,"Story")).Result.OakLeaves);
            Assert.False((await Turn(child,Guid.Empty,"Story")).Result.OakReplySent);
            Assert.True((await Turn(keeper,Guid.Empty,"RelayHome")).IsError);
            var radio=new HolonManager(null,dna,providers);
            var doorId=Guid.NewGuid();
            var host=await radio.SaveSettingsConditionallyAsync(keeper,"CrossTimeStory",_=>new(){Result=new(){
                ["rift.CellDefended"]=Guid.NewGuid().ToString("N"),["rift.Powered"]=Guid.NewGuid().ToString("N"),
                ["rift.Escaped"]=Guid.NewGuid().ToString("N"),["rift.BlueDoor"]=doorId.ToString("N"),["rift.end"]="1"
            }});
            Assert.False(host.IsError,host.Message);
            Assert.True((await Turn(child,Guid.Empty,"RelayHome")).IsError);
            Assert.True((await Turn(keeper,Guid.Empty,"RelayPark")).IsError);
            Assert.True((await Turn(keeper,Guid.Empty,"SendRelay",4)).IsError);
            Assert.False((await Turn(keeper,Guid.Empty,"Story")).Result.BlueDoorPending);
            Assert.True((await Turn(keeper,Guid.Empty,"RecoverCard",5)).IsError);
            int step=0;
            foreach(var action in new[]{"RelayHome","ClearWrapper","ClearCan","ClearBag","SendRelay"})
            {
                var next=await Turn(keeper,Guid.Empty,action,step);
                Assert.False(next.IsError,next.Message);
                Assert.Equal(step+1,next.Result.RelayProgress);
                Assert.Equal(step==4,next.Result.BlueInBag);
                var repeat=await Turn(keeper,Guid.Empty,action,step++);
                Assert.False(repeat.IsError,repeat.Message);
            }
            var card=Assert.Single(bags[keeper].Inventory.Where(i=>i.Name=="Blue Access Card"));
            Assert.True(CrossTimeManager.BlueReceipt(bags[keeper].MetaData,doorId,out var awarded));
            Assert.Equal(card.Id,awarded);
            var now=DateTimeOffset.UtcNow;
            var open=new CrossTimeManager.RiftEvent(Guid.NewGuid(),keeper,"ODOOM","BlueOpened",now,now);
            Task<string> Host(CrossTimeManager.RiftEvent e)=>CrossTimeManager.SaveCheckpointWithStoreAsync(e,radio,inventory);
            Assert.Equal("invalid",await Host(open with { Started=now.AddMinutes(-1) }));
            Assert.Equal("invalid",await Host(open with { Game="OQUAKE" }));
            Assert.Equal("pending",await Host(open with { Step="Displaced" }));
            Assert.True((await inventory.UseRelayCardAsync(keeper,card.Id,Guid.NewGuid())).IsError);
            Assert.True((await inventory.RemoveItemFromAvatarInventoryAsync(keeper,card.Id)).IsError);
            Assert.False(AvatarManager.PlanAvatarTransfer(bags[keeper].Inventory,card.Name,card.Id,1,out _,out _));
            Assert.False(AvatarManager.PlanAvatarTransfer(bags[keeper].Inventory,card.Name,null,1,out _,out _));
            var ordinary=new NextGenSoftware.OASIS.API.Core.Objects.InventoryItem {
                Id=Guid.NewGuid(),Name="Blue Keycard",Quantity=1,GameSource="ODOOM",ItemType=InventoryItemType.KeyItem
            };
            Assert.True(AvatarManager.PlanAvatarTransfer(new IInventoryItem[]{ordinary},ordinary.Name,ordinary.Id,1,out _,out _));
            Assert.True(bags[keeper].Inventory.Remove(card));
            var afterUse=await Turn(keeper,Guid.Empty,"SendRelay",4);
            Assert.False(afterUse.Result.BlueInBag);
            Assert.False(afterUse.Result.BlueDoorPending);
            Assert.Equal(5,afterUse.Result.RelayProgress);
            Assert.DoesNotContain(bags[keeper].Inventory,i=>i.Name=="Blue Access Card");
            var attempt=System.IO.Path.Combine(System.IO.Path.GetTempPath(),open.Id.ToString("D")+".rift");
            try
            {
                await System.IO.File.WriteAllTextAsync(attempt,System.Text.Json.JsonSerializer.Serialize(open));
                Assert.Equal("invalid",await RankedRoundWorker.ImportRift(attempt,DateTimeOffset.UtcNow,Host));
                Assert.False(System.IO.File.Exists(attempt));
                Assert.True(System.IO.File.Exists(attempt+".invalid"));
            }
            finally
            {
                System.IO.File.Delete(attempt);
                System.IO.File.Delete(attempt+".invalid");
            }
            Assert.True((await Turn(child,Guid.Empty,"RecoverCard",5)).IsError);
            Assert.True((await Turn(keeper,Guid.Empty,"RecoverCard",4)).IsError);
            Assert.False(await inventory.RecoverRelayCardAsync(keeper,Guid.NewGuid()));
            for(int recoveryAttempt=0;recoveryAttempt<2;recoveryAttempt++)
            {
                var restored=await Turn(keeper,Guid.Empty,"RecoverCard",5);
                Assert.False(restored.IsError,restored.Message);
                Assert.True(restored.Result.BlueInBag);
                Assert.Equal(card.Id,Assert.Single(bags[keeper].Inventory.Where(CrossTimeManager.IsRelayCard)).Id);
            }
            open=open with {Id=Guid.NewGuid()};
            // Simulate a lost reply between the inventory save and story write.
            Assert.True((await inventory.UseRelayCardAsync(keeper,card.Id,doorId)).Result);
            var confirming=(await Turn(keeper,Guid.Empty,"Story")).Result;
            Assert.True(confirming.BlueDoorPending);
            Assert.False(confirming.BlueInBag);
            Assert.Equal("BlueDoor",confirming.RiftCheckpoint);
            Assert.True((await Turn(keeper,Guid.Empty,"RecoverCard",5)).IsError);
            Assert.DoesNotContain(bags[keeper].Inventory,i=>i.Id==card.Id);
            Assert.Equal("saved",await Host(open));
            Assert.Equal("saved",await Host(open));
            Assert.Equal("duplicate",await Host(open with {Id=Guid.NewGuid()}));
            var opened=(await Turn(keeper,Guid.Empty,"Story")).Result;
            Assert.Equal("BlueOpened",opened.RiftCheckpoint);
            Assert.False(opened.BlueDoorPending);
            Assert.Equal("saved",await Host(open with {Id=Guid.NewGuid(),Step="Displaced"}));
            Assert.Equal("Displaced",(await Turn(keeper,Guid.Empty,"Story")).Result.RiftCheckpoint);
            Assert.DoesNotContain(bags[keeper].Inventory,i=>i.Id==card.Id);
            Assert.True((await Turn(keeper,Guid.Empty,"SendRelay",4)).IsError);
        }
        finally
        {
            Environment.SetEnvironmentVariable(links,priorLinks);
            Environment.SetEnvironmentVariable(adults,priorAdults);
        }
        var replay=await Turn(keeper,last.SessionId,"FindKey",bloom.Result.Revision,operation);
        Assert.False(replay.IsError,replay.Message);
        Assert.True(replay.Result.KeyCollected);
        Assert.False(CrossTimeManager.CarriesKey(bags[keeper].Inventory,true));
    }

    [Fact]
    public async Task SanctuaryKeepsFirstGuideWhenTwoHostsObserveAnEmptyRole()
    {
        var keeper=Guid.NewGuid();
        var guide=Guid.NewGuid();
        var other=Guid.NewGuid();
        var id=Guid.NewGuid();
        var stored=new Dictionary<Guid,IHolon>();
        var dna=CreateDna(HyperDriveModes.V2);
        var providers=new ProviderManager(null,dna);
        var provider=CreateQueryableProvider(ProviderType.IPFSOASIS,"cross-time-race");
        provider.Setup(x=>x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        MessagingQueryProviderDouble.Attach(provider,()=>stored.Values);
        MessagingQueryProviderDouble.AttachConditionalStore(provider,stored);
        providers.RegisterProvider(provider.Object).Should().BeTrue();
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        Task<OASISResult<CrossTimeView>> Turn(Guid actor,string action,Guid operation)=>
            CrossTimeManager.PlayWithStoreAsync(actor,new CrossTimeCommand{
                SessionId=id,OperationId=operation,Action=action},new HolonManager(null,dna,providers));
        var opening=Guid.NewGuid();
        var opened=await Turn(keeper,"Sanctuary",opening);
        Assert.False(opened.IsError,opened.Message);
        var snapshot=StoredRecordJson.Serialize(stored[id]);
        var first=Guid.NewGuid();
        var joined=await Turn(guide,"Join",first);
        Assert.False(joined.IsError,joined.Message);
        // Simulate both optional bookmark writes being lost after the gate committed.
        foreach(var key in stored.Keys.Where(k=>k!=id).ToArray()) stored.Remove(key);
        var links=new HolonManager(null,dna,providers);
        Assert.False((await Turn(keeper,"Read",first)).IsError);
        Assert.False((await Turn(guide,"Read",Guid.NewGuid())).IsError);
        Assert.Equal(Guid.Empty,await CrossTimeManager.LastGateAsync(links,keeper,false));
        Assert.Equal(Guid.Empty,await CrossTimeManager.LastGateAsync(links,guide,true));
        Assert.False((await Turn(keeper,"Read",opening)).IsError);
        Assert.False((await Turn(guide,"Read",first)).IsError);
        Assert.Equal(id,await CrossTimeManager.LastGateAsync(links,keeper,false));
        Assert.Equal(id,await CrossTimeManager.LastGateAsync(links,guide,true));
        var newer=Guid.NewGuid();
        Assert.True(await CrossTimeManager.RememberGateAsync(links,guide,true,newer));
        Assert.False((await Turn(guide,"Read",first)).IsError);
        Assert.Equal(newer,await CrossTimeManager.LastGateAsync(links,guide,true));
        for(int i=0;i<4;i++)
        {
            newer=Guid.NewGuid();
            Assert.True(await CrossTimeManager.RememberGateAsync(links,guide,true,newer));
        }
        Assert.False((await Turn(guide,"Read",first)).IsError);
        var history=await links.ReadAllSettingsFromWriteAuthorityAsync(guide,"CrossTime");
        Assert.Equal(new[]{newer,id},CrossTimeManager.RecentGates(history.Result,true).Take(2));
        // Deliver the earlier observation to the racing host. Writes still see the live revision.
        bool stale=true;
        provider.Setup(x=>x.LoadHolonAsync(id,It.IsAny<bool>(),It.IsAny<bool>(),It.IsAny<int>(),
            It.IsAny<bool>(),It.IsAny<bool>(),It.IsAny<int>())).ReturnsAsync(()=>{
                var row=stale ? StoredRecordJson.DeserializeStored<Holon>(snapshot) : stored[id];
                stale=false;
                return new OASISResult<IHolon>(row){IsLoaded=true};
            });
        Assert.True((await Turn(other,"Join",Guid.NewGuid())).IsError);
        Assert.False(stale);
        var replay=await Turn(guide,"Join",first);
        Assert.False(replay.IsError,replay.Message);
        Assert.Equal(2,replay.Result.Revision);
        Assert.Equal(guide,CrossTimeManager.ReadGate(stored[id],id).Guide);
    }

    [Fact]
    public async Task OvernightAdventureReturnsUsePrivateDailyStampsWithoutChangingVisitRewards()
    {
        var actor=Guid.NewGuid();
        var stored=new Dictionary<Guid,IHolon>();
        var dna=CreateDna(HyperDriveModes.V2);
        var providers=new ProviderManager(null,dna);
        var provider=CreateQueryableProvider(ProviderType.IPFSOASIS,"adventure-days");
        provider.Setup(x=>x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        MessagingQueryProviderDouble.Attach(provider,()=>stored.Values);
        MessagingQueryProviderDouble.AttachConditionalStore(provider,stored);
        providers.RegisterProvider(provider.Object).Should().BeTrue();
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        HolonManager Restart()=>new HolonManager(null,dna,providers);
        var start=new DateTime(2026,12,31,23,59,0,DateTimeKind.Utc);
        var visit=new PlaceVisitRecord{Id=Guid.NewGuid(),VisitedUtc=start,Karma=50,Category="Park",PlaceId="private-place"};
        Task<bool> Save(int minutes)=>KarmaManager.RememberAdventureReturnAsync(Restart(),actor,visit,start.AddMinutes(minutes));
        Assert.True(await Save(0));
        Assert.Empty(stored);
        visit.Category="Shop";
        Assert.False(await Save(1));
        visit.Category="Forest";
        Assert.True(await Save(1));
        Assert.True(await Save(2));
        Assert.True(await Save(1441));
        Assert.Single(stored);
        var state=await Restart().ReadAllSettingsFromWriteAuthorityAsync(actor,KarmaManager.AdventureSettings);
        Assert.Equal(new[]{start.AddMinutes(1),start.AddMinutes(1441)},KarmaManager.AdventureReturns(state.Result));
        string raw=state.Result[KarmaManager.AdventureCheckIns].ToString();
        Assert.DoesNotContain(visit.PlaceId,raw);
        Assert.DoesNotContain(visit.Id.ToString(),raw);
        Assert.Equal(50,visit.Karma);
        Assert.Equal(start,visit.VisitedUtc);
    }

    [Fact]
    public async Task OurWorldNestUsesActiveVisitsAndHatchesOnlyOnce()
    {
        var avatarId = Guid.NewGuid();
        var stored = new Dictionary<Guid,IHolon>();
        var dna = CreateDna(HyperDriveModes.V2);
        var providerManager = new ProviderManager(null, dna);
        var provider = CreateQueryableProvider(ProviderType.IPFSOASIS, "isolated-eggs-durable");
        provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        bool refuseBook=false;
        bool refuseProjection=false;
        bool injectConcurrentFind=false;
        bool injectConcurrentCare=false;
        MessagingQueryProviderDouble.Attach(provider,()=>stored.Values);
        MessagingQueryProviderDouble.AttachConditionalStore(provider,stored,
            row=>refuseBook && row.MetaData?.ContainsKey("fern")==true ? "Offline story book" :
                refuseProjection && row.MetaData?.ContainsKey("entries")==true ? "Simulated lost event projection" : null);
        Holon Decode(string json)=>StoredRecordJson.DeserializeStored<Holon>(json);
        OASISResult<IHolon> Read(Guid id)
        {
            if(injectConcurrentCare && stored.TryGetValue(id,out var book) && book.MetaData.ContainsKey("fern"))
            {
                injectConcurrentCare=false;
                var other=Decode(StoredRecordJson.Serialize(book));
                other.MetaData["seed"]=CrossTimeManager.TendSeed(null!,DateTime.UtcNow);
                other.MetaData["otherPage"]="kept";
                CosmicConcurrency.SetProviderRevisionId(other,ProviderType.IPFSOASIS,Guid.NewGuid());
                stored[id]=other;
                return new OASISResult<IHolon>(book){IsLoaded=true};
            }
            if(injectConcurrentFind && stored.TryGetValue(id,out var original) && original.MetaData.ContainsKey("collection"))
            {
                injectConcurrentFind=false;
                var next=Decode(StoredRecordJson.Serialize(original));
                var bag=Newtonsoft.Json.JsonConvert.DeserializeObject<List<Egg>>(next.MetaData["collection"].ToString());
                bag.Add(new Egg{Id=Guid.NewGuid(),AvatarId=avatarId,Name="Other device",DiscoveryMethod=EggDiscoveryMethod.PetExpedition});
                next.MetaData["collection"]=Newtonsoft.Json.JsonConvert.SerializeObject(bag);
                CosmicConcurrency.SetProviderRevisionId(next,ProviderType.IPFSOASIS,Guid.NewGuid());
                stored[id]=next;
                return new OASISResult<IHolon>(original){IsLoaded=true};
            }
            return stored.TryGetValue(id,out var json)
            ?new OASISResult<IHolon>(Decode(StoredRecordJson.Serialize(json))) {IsLoaded=true}
            :new OASISResult<IHolon> {IsError=true,ErrorCode=OASISResultErrorCodes.RecordNotFound};
        }
        OASISResult<IHolon> Save(IHolon row,bool children)
        {
            Assert.Equal(!stored.ContainsKey(row.Id),children);
            stored[row.Id]=Decode(StoredRecordJson.Serialize(row));
            return new OASISResult<IHolon>(Decode(StoredRecordJson.Serialize(stored[row.Id]))) {IsSaved=true,SavedCount=1};
        }
        provider.Setup(value=>value.LoadHolon(It.IsAny<Guid>(),false,true,0,true,false,0))
            .Returns((Guid id,bool a,bool b,int c,bool d,bool e,int f)=>Read(id));
        provider.Setup(value=>value.LoadHolonAsync(It.IsAny<Guid>(),false,true,0,true,false,0))
            .ReturnsAsync((Guid id,bool a,bool b,int c,bool d,bool e,int f)=>Read(id));
        foreach(var children in new[] {false,true})
        {
            provider.Setup(value=>value.SaveHolon(It.IsAny<IHolon>(),children,true,0,true,false))
                .Returns((IHolon row,bool a,bool b,int c,bool d,bool e)=>Save(row,a));
            provider.Setup(value=>value.SaveHolonAsync(It.IsAny<IHolon>(),children,true,0,true,false))
                .ReturnsAsync((IHolon row,bool a,bool b,int c,bool d,bool e)=>Save(row,a));
        }
        providerManager.RegisterProvider(provider.Object).Should().BeTrue();
        providerManager.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();

        var settings = new HolonManager(null,dna,providerManager);
        var visits = Enumerable.Range(1,4).Select(i => new PlaceVisitRecord {
            Id=Guid.NewGuid(), PlaceId="park"+i, Category="Park", VisitedUtc=DateTime.UtcNow }).ToList();
        var saved = await settings.SaveSettingsAsync(avatarId,"karma",new Dictionary<string,object> {
            ["placeVisits.v1"] = Newtonsoft.Json.JsonConvert.SerializeObject(visits),
            ["activePlaces.v1"] = Newtonsoft.Json.JsonConvert.SerializeObject(visits.Select(v=>v.PlaceId)) });
        saved.Result.Should().BeTrue("the visit should persist. Provider response {0}", saved.Message);
        var witness=Guid.NewGuid();
        var rescued=new CrossTimeManager.Gate {Keeper=avatarId,Guide=witness};
        Assert.False(await CrossTimeManager.RememberFernAsync(settings,rescued,avatarId));
        rescued.FernRescued=true;
        Assert.False(await CrossTimeManager.RememberFernAsync(settings,rescued,witness));
        Assert.False(await CrossTimeManager.HasFernMemoryAsync(settings,witness));
        var firstGate=Guid.NewGuid();
        int Credits()=>stored.Values.Sum(row=>row.MetaData?.Keys.Count(key=>key.StartsWith("dino_"))??0);
        Assert.False(await CrossTimeManager.RememberFernAsync(settings,rescued,witness,firstGate));
        Assert.Equal(0,Credits());
        rescued.GuideAtRescue=true;
        refuseBook=true;
        Assert.False(await CrossTimeManager.RememberFernAsync(settings,rescued,witness,firstGate));
        Assert.Equal(1,Credits());
        refuseBook=false;
        Assert.True(await CrossTimeManager.RememberFernAsync(settings,rescued,witness,firstGate));
        Assert.Equal(1,Credits());
        Assert.True(await CrossTimeManager.RememberFernAsync(settings,rescued,witness,Guid.NewGuid()));
        Assert.Equal(2,Credits());
        Assert.True(await CrossTimeManager.RememberFernAsync(settings,rescued,avatarId,firstGate));
        Assert.Equal(3,Credits());
        Assert.True(await CrossTimeManager.RememberFernAsync(settings,rescued,witness));
        Assert.True(await CrossTimeManager.RememberFernAsync(settings,rescued,witness));
        Assert.False(await CrossTimeManager.RememberFernAsync(settings,rescued,Guid.NewGuid()));
        var bookStore=new HolonManager(null,dna,providerManager);
        Assert.True(await CrossTimeManager.HasFernMemoryAsync(bookStore,witness));
        Assert.True(await CrossTimeManager.HasFernMemoryAsync(bookStore,avatarId));
        // Fern's seed needs the rescue, survives a restart and grows once a day.
        var stranger=await CrossTimeManager.SeedAsync(settings,Guid.NewGuid(),true);
        Assert.True(stranger.IsError);
        Assert.Null((await CrossTimeManager.SeedAsync(settings,witness,false)).Result);
        injectConcurrentCare=true;
        var tended=await CrossTimeManager.SeedAsync(settings,witness,true);
        Assert.False(injectConcurrentCare);
        Assert.False(tended.IsError,tended.Message);
        Assert.False(tended.IsSaved);
        var afterRace=await bookStore.ReadAllSettingsFromWriteAuthorityAsync(witness,"CrossTimeStory");
        Assert.Equal("kept",afterRace.Result["otherPage"].ToString());
        Assert.Equal(1,CrossTimeManager.ReadSeed(tended.Result).Days);
        Assert.Equal(tended.Result,(await CrossTimeManager.SeedAsync(bookStore,witness,true)).Result);
        Assert.True(await CrossTimeManager.HasFernMemoryAsync(bookStore,witness));
        // A solo park rescue never opens a gate. Fern in the bag is enough to start the seed.
        var solo=Guid.NewGuid();
        InventoryItem Bag(string name,string game="Our World",int count=1) => new InventoryItem {
            Id=Guid.NewGuid(), Name=name, GameSource=game, Quantity=count, ItemType=InventoryItemType.QuestItem };
        foreach(var bag in new[] { null, Array.Empty<InventoryItem>(), new[]{Bag("Gold Key")},
            new[]{new InventoryItem{Id=Guid.Empty,Name="Fern the Stegosaurus",GameSource="Our World",Quantity=1,ItemType=InventoryItemType.QuestItem}}, new[]{Bag("Fern the Stegosaurus","ODOOM")}, new[]{Bag("Fern the Stegosaurus",count:0)} })
            Assert.False(await CrossTimeManager.RememberOwnedFernAsync(settings,solo,bag));
        Assert.True((await CrossTimeManager.SeedAsync(settings,solo,true)).IsError);
        Assert.True(await CrossTimeManager.RememberOwnedFernAsync(settings,solo,new[]{Bag("Gold Key"),Bag("Fern the Stegosaurus")}));
        Assert.True(await CrossTimeManager.HasFernMemoryAsync(bookStore,solo));
        Assert.Equal(1,CrossTimeManager.ReadSeed((await CrossTimeManager.SeedAsync(bookStore,solo,true)).Result).Days);
        var malformed=await settings.SaveSettingsConditionallyAsync(solo,"CrossTimeStory",_ =>
            new OASISResult<Dictionary<string,object>>{Result=new(){{"seed","unreadable"}}});
        Assert.True(malformed.Result);
        Assert.True((await CrossTimeManager.SeedAsync(bookStore,solo,false)).IsError);
        Assert.True((await CrossTimeManager.SeedAsync(bookStore,solo,true)).IsError);
        var unchanged=await settings.ReadAllSettingsFromWriteAuthorityAsync(solo,"CrossTimeStory");
        Assert.Equal("unreadable",unchanged.Result["seed"].ToString());
        var keeperGate=Guid.NewGuid();
        var guideGate=Guid.NewGuid();
        Assert.True(await CrossTimeManager.RememberGateAsync(settings,avatarId,false,keeperGate));
        Assert.True(await CrossTimeManager.RememberGateAsync(settings,avatarId,true,guideGate));
        Assert.Equal(keeperGate,await CrossTimeManager.LastGateAsync(settings,avatarId,false));
        Assert.Equal(guideGate,await CrossTimeManager.LastGateAsync(settings,avatarId,true));
        Assert.Equal(Guid.Empty,await CrossTimeManager.LastGateAsync(settings,Guid.NewGuid(),true));
        // The Guide's book write was lost. A newer invitation must not hide the crossing.
        var helper=Guid.NewGuid();
        var oldGate=Guid.NewGuid();
        var newer=Guid.NewGuid();
        var crossing=new CrossTimeManager.Gate {Keeper=avatarId,Guide=helper,Revision=8,
            Stage="Forge",FernRescued=true,GuideAtRescue=true};
        var portal=new STARNETHolon(HolonType.Portal){Id=oldGate,ParentHolonId=avatarId,CreatedByAvatarId=avatarId,
            MetaData=new Dictionary<string,object>{{CrossTimeManager.Key,Newtonsoft.Json.JsonConvert.SerializeObject(crossing)}}};
        CosmicConcurrency.SetProviderRevisionId(portal,ProviderType.IPFSOASIS,Guid.NewGuid());
        stored[oldGate]=portal;
        Assert.True(await CrossTimeManager.RememberGateAsync(settings,helper,true,oldGate));
        Assert.True(await CrossTimeManager.RememberGateAsync(settings,helper,true,newer));
        Assert.True(await CrossTimeManager.RepairGuidePageAsync(bookStore,helper));
        Assert.True(await CrossTimeManager.HasFernMemoryAsync(settings,helper));
        Assert.Equal(newer,await CrossTimeManager.LastGateAsync(bookStore,helper,true));
        var visitor=Guid.NewGuid();
        Assert.True(await CrossTimeManager.RememberGateAsync(settings,visitor,true,oldGate));
        Assert.False(await CrossTimeManager.RepairGuidePageAsync(bookStore,visitor));
        Assert.False(await CrossTimeManager.HasFernMemoryAsync(settings,visitor));
        var teamId=Guid.NewGuid();
        Assert.True(await HarmonyArenaManager.RememberTeamAsync(settings,avatarId,teamId));
        Assert.Equal(teamId,await HarmonyArenaManager.LastTeamAsync(settings,avatarId));
        var secondTeam=Guid.NewGuid();
        Assert.True(await HarmonyArenaManager.RememberTeamAsync(settings,avatarId,secondTeam));
        Assert.True(await HarmonyArenaManager.RememberTeamAsync(settings,avatarId,teamId));
        var savedTeams=await settings.ReadAllSettingsFromWriteAuthorityAsync(avatarId,"HarmonyArena");
        Assert.Equal(new[]{teamId,secondTeam},HarmonyArenaManager.RecentTeams(savedTeams.Result).ToArray());
        Assert.Equal(Guid.Empty,await HarmonyArenaManager.LastTeamAsync(settings,Guid.NewGuid()));
        EggsManager Restart() => new EggsManager(null,dna,providerManager);
        Task<OASISResult<Egg>> Collect(Guid visit) => Restart().DiscoverEggAsync(avatarId,
            EggType.Bronze,"Egg",visit,"Our World Nest",EggDiscoveryMethod.OurWorldNest);
        (await Collect(Guid.NewGuid())).IsError.Should().BeTrue();
        var game=new Tournament {Name="Hatchling relay",CreatedBy=Guid.NewGuid(),CompetitionType=CompetitionType.EggCollection,
            Status=TournamentStatus.Registration,StartDate=DateTime.UtcNow.AddHours(1),EndDate=DateTime.UtcNow.AddHours(2),
            RegistrationStart=DateTime.UtcNow.AddHours(-2),RegistrationEnd=DateTime.UtcNow.AddMinutes(10)};
        var events=CompetitionManager.ForData(settings);
        Assert.False((await events.SaveTournamentAsync(game)).IsError);
        Assert.True((await events.JoinTournamentAsync(avatarId,game.Id,CompetitionType.EggCollection)).Result);
        game.Status=TournamentStatus.Active;
        game.RegistrationEnd=DateTime.UtcNow.AddMinutes(-2);
        game.StartDate=DateTime.UtcNow.AddMinutes(-1);
        Assert.False((await events.SaveTournamentAsync(game)).IsError);
        refuseProjection=true;
        var first=await Collect(visits[0].Id);
        Assert.False(first.IsError,first.Message);
        Assert.True(first.IsWarning);
        var egg=first.Result;
        refuseProjection=false;
        egg.Nest.Size.Should().Be("Tiny");
        async Task<long> Points()
        {
            var board = await new CompetitionManager(null,dna,providerManager)
                .GetLeaderboardAsync(CompetitionType.EggCollection,SeasonType.Weekly);
            return board.Result.Single(r => r.AvatarId == avatarId).Score;
        }
        var missing=await events.GetLeaderboardAsync(CompetitionType.EggCollection,SeasonType.Weekly);
        Assert.Empty(missing.Result);
        async Task<long> StoredEventScore()
        {
            var live=await CompetitionManager.ForData(settings).LoadActiveTournamentRecordsAsync(CompetitionType.EggCollection);
            Assert.False(live.IsError,live.Message);
            // Seasonal tournaments can run alongside the one this player joined.
            var participant=Assert.Single(live.Result.Single(t=>t.Id==game.Id).Participants);
            Assert.Equal(avatarId,participant.AvatarId);
            return participant.Score;
        }
        Assert.Equal(0L,await StoredEventScore());
        // The discovery retry repairs the event and five seasonal boards without another egg.
        (await Collect(visits[0].Id)).Result.Id.Should().Be(egg.Id);
        var score = await Points();
        score.Should().BePositive();
        Assert.Equal(score,await StoredEventScore());
        foreach(var season in new[]{SeasonType.Daily,SeasonType.Weekly,SeasonType.Monthly,SeasonType.Quarterly,SeasonType.Yearly})
        {
            var loaded=await events.GetLeaderboardAsync(CompetitionType.EggCollection,season);
            Assert.Equal(score,Assert.Single(loaded.Result).Score);
        }
        (await Collect(visits[0].Id)).Result.Id.Should().Be(egg.Id);
        (await Points()).Should().Be(score);
        // Repeated discovery and opening Events must not credit a second find.
        Assert.Equal(score,await StoredEventScore());
        for(int retry=0;retry<2;retry++)
        {
            var cards=await CompetitionManager.ForData(settings).MyEggEventsAsync(avatarId);
            Assert.False(cards.IsError,cards.Message);
            var card=cards.Result.Single(t=>t.Id==game.Id);
            Assert.True(card.Joined);
            Assert.Equal(score,card.Score);
        }
        (await Restart().HatchEggAsync(avatarId,egg.Id)).IsError.Should().BeTrue();
        refuseProjection=true;
        injectConcurrentFind=true;
        var second=await Collect(visits[1].Id);
        Assert.False(injectConcurrentFind);
        Assert.Single((await Restart().GetAllEggsAsync(avatarId)).Result.Where(e=>e.Name=="Other device"));
        refuseProjection=false;
        Assert.False(second.IsError,second.Message);
        Assert.Equal(score,await Points());
        Assert.Equal(score,await StoredEventScore());
        var repaired=await events.MyEggEventsAsync(avatarId);
        Assert.False(repaired.IsError,repaired.Message);
        Assert.Equal(score+EggsManager.CalculateEggScore(second.Result),await Points());
        Assert.Equal(await Points(),await StoredEventScore());
        (await Collect(visits[2].Id)).IsError.Should().BeFalse();
        (await Collect(visits[3].Id)).IsError.Should().BeTrue();
        var collection = (await Restart().GetAllEggsAsync(avatarId)).Result;
        collection[0].Nest.ReadyUtc = DateTime.UtcNow.AddSeconds(-1);
        await settings.SaveSettingAsync(avatarId,"Eggs","collection",Newtonsoft.Json.JsonConvert.SerializeObject(collection));
        var results = await Task.WhenAll(Restart().HatchEggAsync(avatarId,egg.Id),Restart().HatchEggAsync(avatarId,egg.Id));
        results.Count(r=>r.IsSaved).Should().Be(1);
        var pet = (await Restart().GetAllEggsAsync(avatarId)).Result[0].HatchedPets.Single();
        pet.Element.Should().Be(egg.Nest.Element);
        pet.Id.Should().Be(egg.Id);
        var follow=new SanctuaryCommand {PetId=pet.Id,OperationId=Guid.NewGuid(),Action="Follow"};
        var chosen=await Restart().CareAsync(avatarId,follow);
        Assert.False(chosen.IsError,chosen.Message);
        Assert.True(chosen.Result.IsActive);
        Assert.Equal(1,(await Restart().CareAsync(avatarId,follow)).Result.Progress.Revision);
        var rest=new SanctuaryCommand {PetId=pet.Id,OperationId=Guid.NewGuid(),Action="Rest",Revision=1};
        Assert.False((await Restart().CareAsync(avatarId,rest)).Result.IsActive);
        Assert.True((await Restart().CareAsync(avatarId,follow)).IsError);
        var expeditionEggs=(await Restart().GetAllEggsAsync(avatarId)).Result;
        var companion=expeditionEggs[0].HatchedPets.Single();
        Assert.False(companion.IsActive);
        foreach(var element in new[]{"Earth","Shadow"})
        {
            // The second outing has the exploration bonus on the very same
            // provider as the pet. A global/default journey would miss it.
            if(element=="Shadow")
            {
                var bytes=System.Text.Encoding.UTF8.GetBytes(JourneyManager.Kind+":"+avatarId.ToString("D"));
                var journeyId=new Guid(System.Security.Cryptography.SHA256.HashData(bytes).Take(16).ToArray());
                var skills=new NextGenSoftware.OGEngine.Shared.WorldJourney{
                    Chapter=1,Known=new List<string>{"26.0","26.1","26.2","26.3","26.4"}};
                Assert.True(skills.Valid());
                var journey=new STARNETHolon(HolonType.Custom){
                    Id=journeyId,ParentHolonId=avatarId,CreatedByAvatarId=avatarId,IsPublic=false,
                    CustomHolonType=JourneyManager.Kind,MetaData=new Dictionary<string,object>{
                        {"payload",Newtonsoft.Json.JsonConvert.SerializeObject(skills)}}};
                CosmicConcurrency.SetProviderRevisionId(journey,ProviderType.IPFSOASIS,Guid.NewGuid());
                stored.Add(journeyId,journey);
            }
            companion.Element=element;
            await settings.SaveSettingAsync(avatarId,"Eggs","collection",Newtonsoft.Json.JsonConvert.SerializeObject(expeditionEggs));
            var explore=new SanctuaryCommand {PetId=pet.Id,OperationId=Guid.NewGuid(),Action="Explore",Revision=2};
            var outing=await Restart().CareAsync(avatarId,explore);
            Assert.False(outing.IsError,outing.Message);
            Assert.Equal(companion.Experience+(element=="Shadow"?65:50),outing.Result.Experience);
            Assert.Equal(1,outing.Result.Progress.NatureDays);
            Assert.Equal(element=="Earth" ? 1 : 0,outing.Result.Progress.Crystals);
            var retry=await Restart().CareAsync(avatarId,explore);
            Assert.Equal(outing.Result.Experience,retry.Result.Experience);
            Assert.Equal(1,retry.Result.Progress.NatureDays);
            Assert.Equal(outing.Result.Progress.Crystals,retry.Result.Progress.Crystals);
            explore.Revision=3;
            explore.OperationId=Guid.NewGuid();
            Assert.True((await Restart().CareAsync(avatarId,explore)).IsError);
        }
        foreach(var element in new[]{"Crystal","Fire"})
        {
            companion.Element=element;
            companion.Progress.ReturnUtc=DateTime.UtcNow.AddSeconds(-1);
            await settings.SaveSettingAsync(avatarId,"Eggs","collection",Newtonsoft.Json.JsonConvert.SerializeObject(expeditionEggs));
            var welcome=new SanctuaryCommand {PetId=pet.Id,OperationId=Guid.NewGuid(),Action="Return",Revision=2};
            var expected=element=="Crystal" ? 3 : 2;
            Assert.Equal(expected,(await Restart().CareAsync(avatarId,welcome)).Result.Progress.Crystals);
            Assert.Equal(expected,(await Restart().CareAsync(avatarId,welcome)).Result.Progress.Crystals);
        }
        // Pick a return time whose fixed roll brings an egg home. Free a nest for it.
        var lucky=DateTime.UtcNow.AddMinutes(-1);
        expeditionEggs.RemoveAll(e=>!e.IsHatched);
        while(EggsManager.ExpeditionEgg(avatarId,pet.Id,lucky,expeditionEggs,DateTime.UtcNow)==null) lucky=lucky.AddTicks(-1);
        companion.Progress.ReturnUtc=lucky;
        await settings.SaveSettingAsync(avatarId,"Eggs","collection",Newtonsoft.Json.JsonConvert.SerializeObject(expeditionEggs));
        async Task<long> EventScore()=>(await CompetitionManager.ForData(settings).MyEggEventsAsync(avatarId)).Result.Single(t=>t.Id==game.Id).Score;
        var before=await EventScore();
        var home=new SanctuaryCommand {PetId=pet.Id,OperationId=Guid.NewGuid(),Action="Return",Revision=2};
        for(int attempt=0;attempt<2;attempt++)
        {
            var back=await Restart().CareAsync(avatarId,home);
            Assert.False(back.IsError,back.Message);
            var found=(await Restart().GetAllEggsAsync(avatarId)).Result
                .Single(e=>e.DiscoveryMethod==EggDiscoveryMethod.PetExpedition);
            Assert.Equal(found.Name,back.Result.Progress.FoundEgg);
            Assert.False(found.IsHatched);
            Assert.Null(EggsManager.ExpeditionEgg(avatarId,pet.Id,lucky,new[]{found},DateTime.UtcNow));
        }
        // An expedition egg never adds points to a nature tournament.
        Assert.Equal(before,await EventScore());

        // A second companion in a shared nest owns its own care receipt. Simulate
        // losing the response, reopening the collection and retrying from another device.
        var shared=(await Restart().GetAllEggsAsync(avatarId)).Result;
        var nest=shared.Single(e=>e.Id==egg.Id);
        var sibling=nest.Nest.Hatch(Guid.NewGuid(),DateTime.UtcNow);
        nest.HatchedPets.Add(sibling);
        await settings.SaveSettingAsync(avatarId,"Eggs","collection",Newtonsoft.Json.JsonConvert.SerializeObject(shared));
        var rename=new SanctuaryCommand {PetId=sibling.Id,OperationId=Guid.NewGuid(),Action="Name",Choice="Pip"};
        var renamed=await Restart().CareAsync(avatarId,rename);
        Assert.False(renamed.IsError,renamed.Message);
        var replay=await Restart().CareAsync(avatarId,rename);
        Assert.False(replay.IsError,replay.Message);
        Assert.Equal(1,replay.Result.Progress.Revision);
        var restored=(await Restart().GetAllEggsAsync(avatarId)).Result.Single(e=>e.Id==egg.Id).HatchedPets;
        Assert.Equal(2,restored.Count);
        Assert.Equal(home.OperationId,restored.Single(p=>p.Id==pet.Id).Progress.LastOperation);
        var savedSibling=restored.Single(p=>p.Id==sibling.Id);
        Assert.Equal("Pip",savedSibling.Name);
        Assert.Equal(rename.OperationId,savedSibling.Progress.LastOperation);
        Assert.Equal(1,savedSibling.Progress.Revision);
        rename.Choice="Luna";
        Assert.True((await Restart().CareAsync(avatarId,rename)).IsError);
    }
}

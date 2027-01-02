using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Enums;
using System;
using System.Linq;
using System.Threading.Tasks;
using Season = NextGenSoftware.OASIS.API.Core.Enums.SeasonType;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed class ActivityBadgeTests
{
    [Fact]
    public void FirstBadgeReceiptMatchesMillisecondStorage()
    {
        var now=new DateTime(2026,12,28,17,0,0,DateTimeKind.Utc).AddTicks(1234567);
        var badge=new KarmaManager.Badge("field.dino.1","Jurassic Lifeguard","Rescue",now,"Our World");
        var award=KarmaManager.MakeBadge(Guid.NewGuid(),badge);
        Assert.Equal(now.AddTicks(-4567),award.AchievementEarnt);
        Assert.Equal(DateTimeKind.Utc,award.AchievementEarnt.Kind);
        Assert.Equal(badge.Code,award.KarmaSourceDesc);
        var exact=badge with {EarnedUtc=award.AchievementEarnt};
        Assert.Equal(exact.EarnedUtc,KarmaManager.MakeBadge(Guid.NewGuid(),exact).AchievementEarnt);
    }

    [Fact]
    public void ChangedRescueNeedsFreshConsentAndConfirmedJoinCanRepairItsBookmark()
    {
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid();
        var guest = Guid.NewGuid();
        var gate = new CrossTimeManager.Gate { Keeper = Guid.NewGuid(), Until = now.AddMinutes(10),
            Sanctuary = true, Revision = 1 };
        var preview = CrossTimeManager.PreviewGate(gate,id,guest,now);
        Assert.Equal(1,preview.Revision);
        CrossTimeManager.Apply(gate,gate.Keeper,new CrossTimeCommand {
            SessionId=id, Action="Align", OperationId=Guid.NewGuid(), Revision=1
        },null,now);
        var join = new CrossTimeCommand {
            SessionId=id, Action="Join", OperationId=Guid.NewGuid(), Revision=preview.Revision
        };
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,guest,join,null,now));
        Assert.Equal(Guid.Empty,gate.Guide);
        Assert.False(gate.Receipts.ContainsKey(join.OperationId));
        var updated = CrossTimeManager.PreviewGate(gate,id,guest,now);
        Assert.Equal("Flood",updated.Stage);
        join.Revision=updated.Revision;
        var accepted = CrossTimeManager.Apply(gate,guest,join,null,now);
        Assert.True(accepted.Joined);
        Assert.Equal(accepted.Revision,CrossTimeManager.Apply(gate,guest,join,null,now).Revision);
        var read = new CrossTimeCommand {SessionId=id, Action="Read", OperationId=join.OperationId};
        Assert.True(CrossTimeManager.CanRepairGateLink(gate,guest,read));
        Assert.False(CrossTimeManager.CanRepairGateLink(gate,gate.Keeper,read));
        Assert.False(CrossTimeManager.CanRepairGateLink(gate,Guid.NewGuid(),read));
    }

    [Fact]
    public void RescuePreviewLeavesTheHelperSeatFreeAndKeepsTheLandmarkPrivate()
    {
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid();
        var guest = Guid.NewGuid();
        var gate = new CrossTimeManager.Gate { Keeper = Guid.NewGuid(), Until = now.AddSeconds(90),
            Landmark = "Private", Signal = "Private", Revision = 4, Sanctuary = true };
        CrossTimeView Preview() => CrossTimeManager.PreviewGate(gate,id,guest,now);
        foreach(var stage in new[] {"Leaves","Flood","Shield","Defence","Rescue","Forge","Capsule"})
        {
            gate.Stage = stage;
            var view = Preview();
            Assert.Equal(stage, view.Stage);
            Assert.Equal(90, view.RemainingSeconds);
            Assert.Equal(id, view.SessionId);
            Assert.Null(view.Signal);
            Assert.Null(view.Role);
            Assert.False(view.Sanctuary);
            Assert.Empty(view.Actions);
            Assert.Equal(Guid.Empty, gate.Guide);
            Assert.Equal(4, gate.Revision);
            Assert.Empty(gate.Receipts);
        }
        Assert.Null(CrossTimeManager.PreviewGate(gate,id,gate.Keeper,now));
        Assert.Null(CrossTimeManager.PreviewGate(gate,id,guest,gate.Until));
        gate.Guide = Guid.NewGuid();
        Assert.Null(Preview());
        gate.Guide = Guid.Empty;
        gate.Stage = "Buried";
        Assert.Null(Preview());
        gate.Stage = "Bloom";
        Assert.Null(Preview());
    }

    [Fact]
    public void ArenaPreviewOnlyShowsOpenTeamInvitesWithoutJoining()
    {
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid();
        var match = new HarmonyArenaManager.Match { Mode = "Duel", Until = now.AddMinutes(3),
            Rival = "Private", Message = "Private", Revision = 12 };
        match.Players.Add(new() { Owner = Guid.NewGuid() });
        ArenaView Preview() => HarmonyArenaManager.PreviewInvitation(match, id, now);
        var view = Preview();
        Assert.Equal("Duel", view.Mode);
        Assert.Equal(1, view.Heroes);
        Assert.Equal(180, view.SecondsRemaining);
        Assert.Null(view.Rival);
        Assert.Null(view.Opponents);
        Assert.Null(view.RescueTeam);
        Assert.Empty(view.Choices);
        Assert.Single(match.Players);
        Assert.Equal(12, match.Revision);
        match.Players.Add(new());
        Assert.Null(Preview());
        match.Mode = "Rescue";
        Assert.Equal(2, Preview().Heroes);
        match.Begun = true;
        Assert.Null(Preview());
        match.Begun = false;
        match.Mode = "Practice";
        Assert.Null(Preview());
        match.Mode = "Rescue";
        match.Until = now;
        Assert.Null(Preview());
    }

    [Fact]
    public async Task FieldCreditSurvivesLostAcknowledgementAndStopsAfterThreeAttempts()
    {
        var ledger = new HashSet<Guid>();
        var spot = Guid.NewGuid();
        int calls = 0;
        Assert.True(await CrossTimeManager.RetryFieldCreditAsync(() => {
            if (++calls == 1) return Task.FromResult(false);
            if (ledger.Add(spot)) throw new TimeoutException();
            return Task.FromResult(true);
        }));
        Assert.Single(ledger);
        Assert.Equal(3, calls);
        calls = 0;
        Assert.False(await CrossTimeManager.RetryFieldCreditAsync(() => {
            calls++;
            throw new TimeoutException();
        }));
        Assert.Equal(3, calls);
    }

    [Fact]
    public void AlreadyHatchedOutdoorFriendCountsOnceAcrossEventRetries()
    {
        var now = DateTime.UtcNow;
        var actor = Guid.NewGuid();
        var player = new TournamentParticipant { AvatarId = actor, JoinedAt = now.AddMinutes(-5) };
        var games = new[] { new Tournament {
            CompetitionType = CompetitionType.EggCollection, Status = TournamentStatus.Active,
            StartDate = now.AddHours(-1), EndDate = now.AddHours(1), Participants = new() { player }
        } };
        var friend = new Egg {
            Id = Guid.NewGuid(), AvatarId = actor, Nest = new(), IsHatched = true,
            DiscoveryMethod = EggDiscoveryMethod.OurWorldNest, DiscoveredAt = now
        };
        var points = EggsManager.CalculateEggScore(friend);
        Assert.True(points > 0);
        CompetitionManager.ProjectEggEvents(games, actor, new[] { friend, friend }, now);
        Assert.Equal(points, player.Score);
        Assert.False(CompetitionManager.ProjectEggEvents(games, actor, new[] { friend }, now));
        Assert.Equal(points, player.Score);
    }

    [Fact]
    public async Task NestReplayRepairsBothCompetitionsAfterPartialFailure()
    {
        int seasons = 0, events = 0;
        Task<bool> SeasonSync() => ++seasons == 1 ? throw new TimeoutException() : Task.FromResult(true);
        Task<bool> EventSync() => Task.FromResult(++events != 2);
        Assert.IsType<TimeoutException>(await EggsManager.SyncDiscoveryAsync(SeasonSync, EventSync));
        Assert.NotNull(await EggsManager.SyncDiscoveryAsync(SeasonSync, EventSync));
        Assert.Null(await EggsManager.SyncDiscoveryAsync(SeasonSync, EventSync));
        Assert.Null(await EggsManager.SyncDiscoveryAsync(SeasonSync, null));
        Assert.Equal(4, seasons);
        Assert.Equal(3, events);
    }

    [Fact]
    public void SecretNestMatchesMapAndNeverRollsOnMissingPlace()
    {
        Assert.Equal(0,PetNest.SecretNest(null));
        Assert.Equal(0,PetNest.SecretNest("park-0"));
        Assert.Equal(1,PetNest.SecretNest("park-7"));
        Assert.Equal(2,PetNest.SecretNest("park-17"));
        Assert.True(PetNest.CanBringHome(2,true,6,3));
        Assert.True(PetNest.CanBringHome(2,true,0,0));
        Assert.False(PetNest.CanBringHome(1,true,6,3));
        Assert.False(PetNest.CanBringHome(0,true,0,0));
        Assert.True(PetNest.CanBringHome(1,true,5,3));
    }

    [Fact]
    public void MissingFieldBookDoesNotEraseIndependentAwardsOrReportZeroForUnknownProgress()
    {
        var progress=new Dictionary<string,int>();
        KarmaTransaction Credit(string verb)=>new(){Id=Guid.NewGuid(),RelatedEntityId=Guid.NewGuid(),
            Description="Our World | Gardening | "+verb+" Oak",SourceType=KarmaSourceType.Game,Amount=50};
        var badges=KarmaManager.FieldBadges(new[]{Credit("Planted"),Credit("Watered")},null,5,progress,true)
            .Select(b=>b.Code).ToArray();
        Assert.Equal(new[]{"field.plant.1","field.water.1","field.dino.1","field.geo.1","field.geo.5"},badges);
        Assert.DoesNotContain("field.spot.1",progress.Keys);
        Assert.DoesNotContain("field.dino.5",progress.Keys);
        Assert.Equal(1,progress["field.dino.1"]);
        progress.Clear();
        Assert.Empty(KarmaManager.FieldBadges(Array.Empty<KarmaTransaction>(),null,0,progress));
        Assert.DoesNotContain("field.dino.1",progress.Keys);
        Assert.Empty(KarmaManager.FieldBadges(Array.Empty<KarmaTransaction>(),Array.Empty<string>(),0,progress));
        Assert.Equal(0,progress["field.spot.1"]);
        Assert.Equal(0,progress["field.dino.1"]);
    }

    [Fact]
    public void FieldFindsCountDistinctPlantsGatesAndSpotsWithoutCountingLoveOrReplays()
    {
        var plant=Guid.NewGuid();
        KarmaTransaction Credit(string verb)=>new(){Id=Guid.NewGuid(),RelatedEntityId=plant,
            Description="Our World | Gardening | "+verb+" Oak",SourceType=NextGenSoftware.OASIS.API.Core.Enums.KarmaSourceType.Game,Amount=50};
        var id=Guid.NewGuid().ToString("N");
        var progress=new Dictionary<string,int>();
        var result=KarmaManager.FieldBadges(new[]{Credit("Watered"),Credit("Watered"),Credit("Planted"),Credit("Gave love to")},
            new[]{"spot_"+id,"spot_"+id,"dino_"+id,"spot_bad","_versionStamp"},5,progress).ToArray();
        // Six tracks (tower, plant, water, dino, geo, spot) with six goals each.
        Assert.Equal(36,progress.Count);
        foreach(var track in new[]{"tower","plant","water","dino","geo","spot"})
            Assert.Equal(6,progress.Keys.Count(k=>k.StartsWith("field."+track+".",StringComparison.Ordinal)));
        Assert.Equal(0,progress["field.tower.1"]);
        Assert.Equal(1,progress["field.water.5"]);
        Assert.Equal(1,progress["field.spot.5"]);
        Assert.Equal(1,progress["field.dino.5"]);
        Assert.Equal(6,result.Length);
        Assert.Empty(KarmaManager.FieldBadges(new[]{Credit("Gave love to")},Array.Empty<string>(),0));
    }

    [Fact]
    public async Task ArenaTimeoutDoesNotSkipOtherBoardsOrCup()
    {
        var writes=new List<Season>();
        int cups=0;
        Assert.True(await KarmaManager.PublishArenaScoresAsync(false,season=>{
            writes.Add(season);
            if(writes.Count==1) throw new TimeoutException();
            return Task.FromResult(true);
        },()=>++cups==1?Task.FromException<bool>(new System.IO.IOException()):Task.FromResult(true)));
        Assert.Equal(2,cups);
        Assert.Equal(new[]{Season.Daily,Season.Weekly,Season.Monthly,Season.Quarterly,Season.Yearly,Season.Daily},writes.ToArray());
    }

    [Fact]
    public async Task PersistentArenaOutageLeavesRetryPending()
    {
        int writes=0;
        Assert.False(await KarmaManager.PublishArenaScoresAsync(true,season=>{
            writes++;
            if(season==Season.Weekly) throw new System.Net.Http.HttpRequestException();
            return Task.FromResult(true);
        },()=>throw new InvalidOperationException("Duels do not score in the rescue cup")));
        Assert.Equal(6,writes);
    }

    [Fact]
    public void JournalTiersUnlockOnlyTheirOwnLowerRanks()
    {
        var now=DateTime.UtcNow;
        var tiers=new[]{1,0,0,0,4,1,0,0,0};
        var badges=KarmaManager.JournalKeepsakes(tiers,now).ToList();
        Assert.Equal(6,badges.Count);
        Assert.Equal("Park Ranger IV",badges.Single(x=>x.Code=="journal.4.3").Name);
        Assert.All(badges,b=>Assert.Equal("Nature Journal",b.Source));
        Assert.Empty(KarmaManager.JournalKeepsakes(new int[8],now));
        tiers[0]=6;
        Assert.Empty(KarmaManager.JournalKeepsakes(tiers,now));
        tiers[0]=-1;
        Assert.Empty(KarmaManager.JournalKeepsakes(tiers,now));
    }

    [Fact]
    public void PetAwardsCountHatchesButGiftEggsAreNotOutdoorDiscoveries()
    {
        var eggs=Enumerable.Range(0,10).Select(i=>new Egg{Id=Guid.NewGuid(),Nest=new PetNest(),
            DiscoveryMethod=i<5?NextGenSoftware.OASIS.API.Core.Enums.EggDiscoveryMethod.OurWorldNest:
                NextGenSoftware.OASIS.API.Core.Enums.EggDiscoveryMethod.AdventureReward,
            DiscoveredAt=DateTime.UtcNow,IsHatched=true,HatchedPets=new List<Pet>{new Pet{Id=Guid.NewGuid()}}}).ToList();
        var progress=new Dictionary<string,int>();
        var codes=KarmaManager.PetBadges(eggs.Concat(eggs),progress).Select(b=>b.Code).ToArray();
        Assert.Equal(5,progress["eggs.25"]);
        Assert.Equal(10,progress["pets.25"]);
        Assert.Equal(5,progress["pets.5"]);
        Assert.Equal(new[]{"eggs.5","pets.5","pets.10"},codes);
    }

    [Fact]
    public void PetAwardsCountDistinctCompanionsAcrossNests()
    {
        var pets=Enumerable.Range(0,5).Select(_=>new Pet{Id=Guid.NewGuid()}).ToList();
        var eggs=Enumerable.Range(0,5).Select(_=>new Egg{Id=Guid.NewGuid(),Nest=new PetNest(),
            IsHatched=true,HatchedPets=new List<Pet>{pets[0],null,new Pet{Id=Guid.Empty}}}).ToList();
        Assert.Empty(KarmaManager.PetBadges(eggs));
        eggs[0].HatchedPets=pets;
        Assert.Equal("pets.5",Assert.Single(KarmaManager.PetBadges(eggs)).Code);
    }

    [Fact]
    public void TeamBadgesCountDistinctDaysAndNeverAssumeAPlayerHasRelatives()
    {
        var day=new DateTime(2026,2,1,0,0,0,DateTimeKind.Utc);
        KarmaTransaction Win(int i,string tag)=>new(){Id=Guid.NewGuid(),Timestamp=day.AddDays(i),
            PositiveActivity=tag,Amount=1000,SourceType=NextGenSoftware.OASIS.API.Core.Enums.KarmaSourceType.Game};
        Assert.Empty(KarmaManager.TeamBadges(new[]{Win(0,null)}));
        Assert.Single(KarmaManager.TeamBadges(new[]{Win(0,"TitanPair"),Win(0,"TitanPair")}));
        var history=Enumerable.Range(0,30).Select(i=>Win(i,i==2?"TitanSquad":"TitanPair")).ToList();
        var progress=new Dictionary<string,int>();
        KarmaManager.TeamBadges(history.Take(8).Concat(history.Take(3)),progress).ToList();
        Assert.Equal(8,progress["together.circle"]);
        Assert.Equal(2,progress["together.family"]);
        Assert.Equal(3,progress["together.trio"]);
        var badges=KarmaManager.TeamBadges(history).ToList();
        Assert.Equal(6,badges.Count);
        Assert.Equal(day.AddDays(21),badges.Single(b=>b.Code=="together.family").EarnedUtc);
        Assert.Equal(day.AddDays(2),badges.Single(b=>b.Code=="together.squad").EarnedUtc);
    }

    [Fact]
    public void RecoverPastBadgesOnceAcrossWeeksAndMonths()
    {
        var saturday=new DateTime(2026,1,31,12,0,0,DateTimeKind.Utc);
        var steps=Enumerable.Range(0,20).Select(i=>new KarmaTransaction{
            Id=Guid.NewGuid(),Timestamp=saturday.AddDays(i<5?0:1),
            PositiveActivity="Walking100Steps",Amount=10,
            SourceType=NextGenSoftware.OASIS.API.Core.Enums.KarmaSourceType.Game
        }).ToList();
        var visit=new PlaceVisitRecord{Id=Guid.NewGuid(),Category="Meditation",ActivityCompletedUtc=saturday.AddDays(1)};
        var results=KarmaManager.JourneyBadges(steps.Concat(steps),new[]{visit},Array.Empty<KarmaManager.NatureCredit>()).ToList();
        Assert.Single(results.Where(b=>b.Name=="Sunday Scout"));
        Assert.Equal(saturday.Date.AddDays(1),results.Single(b=>b.Name=="First Trail").EarnedUtc);
        Assert.Contains(results,b=>b.Name=="Peace Out");
        Assert.Contains(results,b=>b.Name=="River Rambler");
        Assert.Contains(results,b=>b.Name=="Moon Walker");
        Assert.DoesNotContain(results,b=>b.Name=="Pathfinder");
    }

    [Fact]
    public void CollectionResetsPartialGoalsEvenOnQuietDaysAndKeepsPastWins()
    {
        var day=new DateTime(2026,1,31,12,0,0,DateTimeKind.Utc);
        var steps=Enumerable.Range(0,5).Select(_=>new KarmaTransaction{
            Id=Guid.NewGuid(),Timestamp=day,PositiveActivity="Walking100Steps",Amount=10,
            SourceType=NextGenSoftware.OASIS.API.Core.Enums.KarmaSourceType.Game}).ToArray();
        var yoga=new PlaceVisitRecord{Id=Guid.NewGuid(),Category="Yoga",ActivityCompletedUtc=day};
        var nature=new[]{new KarmaManager.NatureCredit(day.Date,3600)};
        var progress=new Dictionary<string,int>();
        void Check(int offset)=>KarmaManager.JourneyBadges(steps,new[]{yoga},nature,progress,day.AddDays(offset)).ToList();
        Check(0);
        Assert.Equal(48,progress.Count);
        Assert.Equal(50,progress["journey.week.0"]);
        Assert.Equal(50,progress["journey.week.10"]);
        Assert.Equal(100,progress["journey.week.6"]);
        Check(1);
        Assert.Equal(0,progress["journey.week.0"]);
        Assert.Equal(0,progress["journey.month.0"]);
        Assert.Equal(100,progress["journey.week.6"]);
        Check(13);
        Assert.Equal(25,progress["journey.fortnight.0"]);
        Check(14);
        Assert.Equal(0,progress["journey.fortnight.0"]);
        Assert.Equal(50,progress["journey.lifetime.0"]);
    }

    [Fact]
    public void NatureWindowDropsDayFifteenAndSplitsMidnight()
    {
        var day=new DateTime(2026,2,1,0,0,5,DateTimeKind.Utc);
        var rows=new List<KarmaManager.NatureCredit>();
        KarmaManager.AddNatureCredit(rows,day,20);
        KarmaManager.AddNatureCredit(rows,day,80);
        Assert.Equal(5d,rows.Single(x=>x.Day==day.Date).Seconds);
        Assert.Equal(15d,rows.Single(x=>x.Day==day.Date.AddDays(-1)).Seconds);
        bool Earned(int gap)=>KarmaManager.JourneyBadges(Array.Empty<KarmaTransaction>(),Array.Empty<PlaceVisitRecord>(),
            new[]{new KarmaManager.NatureCredit(day.Date,3600),new KarmaManager.NatureCredit(day.Date.AddDays(gap),3600)})
            .Any(b=>b.Name=="Meadow Friend");
        Assert.True(Earned(13));
        Assert.False(Earned(14));
    }

    [Fact]
    public void AllJourneyCodesAndNamesAreDistinctAndRequireEveryIngredient()
    {
        var day=new DateTime(2026,2,1,0,0,0,DateTimeKind.Utc);
        var walks=Enumerable.Range(0,10000).Select(_=>new KarmaTransaction{Id=Guid.NewGuid(),Timestamp=day,
            PositiveActivity="Walking100Steps",Amount=10,SourceType=NextGenSoftware.OASIS.API.Core.Enums.KarmaSourceType.Game}).ToList();
        var visits=Enumerable.Range(0,100).SelectMany(i=>new[]{"Tennis","Gym","Yoga","Meditation"}.Select(kind=>
            new PlaceVisitRecord{Id=Guid.NewGuid(),Category=kind,ActivityCompletedUtc=day.AddDays(i)})).ToList();
        var nature=Enumerable.Range(0,1000).Select(i=>new KarmaManager.NatureCredit(day.AddDays(i),36000)).ToList();
        var badges=KarmaManager.JourneyBadges(walks,visits,nature).ToList();
        Assert.Equal(48,badges.Select(b=>b.Code).Distinct().Count());
        Assert.Equal(48,badges.Select(b=>b.Name).Distinct().Count());
        Assert.DoesNotContain(KarmaManager.JourneyBadges(walks,visits.Where(v=>v.Category!="Gym"),nature),
            b=>b.Name=="The Human Swiss Army Knife");
    }

    [Fact]
    public void ClockNeedsFreshFixesAtOneVenue()
    {
        var id=Guid.NewGuid();
        var start=DateTime.UtcNow;
        var clock=KarmaManager.AdvanceActivity(null,id,start,start);
        for(int i=20;i<=3600;i+=20)
            clock=KarmaManager.AdvanceActivity(clock,id,start.AddSeconds(i),start.AddSeconds(i));
        Assert.Equal(3600d,clock.Seconds);
        Assert.Same(clock,KarmaManager.AdvanceActivity(clock,id,start.AddSeconds(3601),clock.Fix));
        Assert.Equal(0d,KarmaManager.AdvanceActivity(clock,id,start.AddSeconds(3650),start.AddSeconds(3650)).Seconds);
        Assert.Equal(0d,KarmaManager.AdvanceActivity(clock,Guid.NewGuid(),start.AddSeconds(3620),start.AddSeconds(3620)).Seconds);
    }

    [Fact]
    public void PartnerAndGpsAreBothRequiredAndPaidOnce()
    {
        var now=DateTime.UtcNow;
        var v=new PlaceVisitRecord{Category="Yoga",VenueConfirmedUtc=now};
        var visits=new List<PlaceVisitRecord>{v};
        Assert.False(KarmaManager.ActivityEligible(v,visits,true));
        v.ActivityQualifiedUtc=now;
        v.VenueConfirmedUtc=null;
        Assert.False(KarmaManager.ActivityEligible(v,visits,true));
        Assert.True(KarmaManager.ActivityEligible(v,visits,false));
        v.VenueConfirmedUtc=now;
        Assert.True(KarmaManager.ActivityEligible(v,visits,true));
        v.Karma=100; v.ActivityCompletedUtc=now;
        Assert.False(KarmaManager.ActivityEligible(v,visits,true));
        var other=new PlaceVisitRecord{Category="Yoga",ActivityQualifiedUtc=now,VenueConfirmedUtc=now};
        Assert.False(KarmaManager.ActivityEligible(other,visits,true));
        other.ActivityQualifiedUtc=now.AddDays(1);
        Assert.True(KarmaManager.ActivityEligible(other,visits,true));
    }

    [Fact]
    public void OneAvatarKeepsFirstSourceAcrossApps()
    {
        var now=DateTime.UtcNow;
        var badge=Assert.Single(KarmaManager.ActivityBadges(new[]{
            new PlaceVisitRecord{Category="Tennis",ActivityCompletedUtc=now,OApp="One World"},
            new PlaceVisitRecord{Category="Tennis",ActivityCompletedUtc=now.AddDays(-1),OApp="Our World"},
            new PlaceVisitRecord{Category="Yoga",Karma=100}}));
        Assert.Equal("Our World",badge.Source);
        Assert.Equal("activity.tennis",badge.Code);
        Assert.Equal(60,KarmaManager.ActivityMinutes("Tennis"));
        Assert.Equal(15,KarmaManager.ActivityMinutes("Cafe"));
        Assert.Equal(0,KarmaManager.ActivityMinutes("Park"));
    }
}

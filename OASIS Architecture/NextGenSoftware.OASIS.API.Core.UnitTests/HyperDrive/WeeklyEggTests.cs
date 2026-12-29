using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public class WeeklyEggTests
{
    static readonly DateTime Sunday=new(2026,12,27,0,0,0,DateTimeKind.Utc);

    [Fact]
    public void HostsAgreeThroughYearChangeAndHoldOverridesRemainInEffect()
    {
        var games=new List<Tournament>();
        CompetitionManager.IncludeWeeklyEgg(games,Sunday);
        var game=Assert.Single(games);
        var last=Sunday.AddDays(7).AddTicks(-1);
        Assert.Equal(game.Id,CompetitionManager.WeeklyGiantEgg(last).Id);
        Assert.Equal(last,game.RegistrationEnd);
        Assert.Equal(new DateTime(2027,1,3,0,0,0,DateTimeKind.Utc),game.StartDate);
        Assert.Equal(game.StartDate.AddDays(7),game.EndDate);
        Assert.True(CompetitionManager.EggCard(game,Guid.NewGuid(),last).CanJoin);
        foreach(var status in new[]{TournamentStatus.Cancelled,TournamentStatus.Paused})
        {
            game.Status=status;
            CompetitionManager.IncludeWeeklyEgg(games,last);
            Assert.Same(game,Assert.Single(games));
            Assert.Throws<InvalidOperationException>(()=>CompetitionManager.JoinEggEvent(games,game.Id,Guid.NewGuid(),last));
            Assert.Empty(game.Participants);
        }
        CompetitionManager.IncludeWeeklyEgg(games,game.StartDate);
        Assert.Equal(2,games.Count);
        Assert.NotEqual(game.Id,games.Last().Id);
    }

    [Fact]
    public void OnlyAnOpenWeekCanBeCreatedAndAJoinRetryDoesNotAddASecondSeat()
    {
        var games=new List<Tournament>();
        var game=CompetitionManager.WeeklyGiantEgg(Sunday);
        var actor=Guid.NewGuid();
        foreach(var now in new[]{Sunday.AddTicks(-1),game.StartDate})
            Assert.Throws<InvalidOperationException>(()=>CompetitionManager.JoinEggEvent(games,game.Id,actor,now));
        Assert.Throws<InvalidOperationException>(()=>CompetitionManager.JoinEggEvent(games,game.Id,Guid.Empty,Sunday));
        Assert.Empty(games);
        Assert.True(CompetitionManager.JoinEggEvent(games,game.Id,actor,Sunday));
        Assert.False(CompetitionManager.JoinEggEvent(games,game.Id,actor,Sunday.AddHours(1)));
        var saved=Assert.Single(games);
        Assert.Equal(actor,Assert.Single(saved.Participants).AvatarId);
        Assert.Empty(CompetitionManager.PublicEggEvent(saved).Participants);
        Assert.Equal(1,saved.CurrentParticipants);
    }

    [Fact]
    public void ThreeRealContributorsUnlockOneWinterShellEach()
    {
        var games=new List<Tournament>();
        var game=CompetitionManager.WeeklyGiantEgg(Sunday);
        var players=Enumerable.Range(0,3).Select(_=>Guid.NewGuid()).ToArray();
        foreach(var actor in players) CompetitionManager.JoinEggEvent(games,game.Id,actor,Sunday);
        var saved=Assert.Single(games);
        CompetitionManager.AdvanceEggSchedule(saved,game.StartDate);
        Assert.Equal(TournamentStatus.Active,saved.Status);
        foreach(var actor in players)
        {
            var egg=new Egg{Id=Guid.NewGuid(),AvatarId=actor,DiscoveredAt=game.StartDate,Nest=new PetNest(),EggType=EggType.Gold};
            var before=new Egg{Id=Guid.NewGuid(),AvatarId=actor,DiscoveredAt=game.RegistrationEnd,Nest=new PetNest()};
            Assert.False(CompetitionManager.ProjectEggEvents(games,actor,new[]{before},game.StartDate));
            Assert.True(CompetitionManager.ProjectEggEvents(games,actor,new[]{egg,egg},game.StartDate));
            Assert.False(CompetitionManager.ProjectEggEvents(games,actor,new[]{egg},game.StartDate));
        }
        CompetitionManager.AdvanceEggSchedule(saved,game.EndDate);
        foreach(var actor in players)
        {
            var card=CompetitionManager.EggCard(saved,actor,game.EndDate);
            Assert.True(card.Closed);
            Assert.Equal(3,card.Helpers);
            Assert.Equal("Aurora",card.Shell);
        }
    }
}

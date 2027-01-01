using System;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using Xunit;

public class PublicTournamentTests
{
    [Theory]
    [InlineData(0, 0, 1, true)]
    [InlineData(0, 5, 5, true)]
    [InlineData(0, 5, 6, false)]
    [InlineData(5, 0, 4, false)]
    [InlineData(5, 0, 99, true)]
    [InlineData(5, 5, 5, true)]
    [InlineData(5, 8, 5, true)]
    [InlineData(5, 8, 8, true)]
    [InlineData(5, 8, 9, false)]
    [InlineData(5, 4, 5, false)]
    [InlineData(-1, 4, 1, false)]
    [InlineData(0, -1, 1, false)]
    [InlineData(0, 5, 0, false)]
    public void KarmaLevelBoundsAreInclusive(int min, int max, int level, bool allowed)
    {
        var game = new Tournament { MinLevel = min, MaxLevel = max };
        Assert.Equal(allowed, CompetitionManager.MeetsKarmaLevel(game, level));
    }

    [Fact]
    public void PrivateKarmaEntriesContainOnlyCurrentEventIdsForOneAvatar()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        Tournament Event(Guid player, TournamentStatus status = TournamentStatus.Registration)
        {
            var game = new Tournament { CompetitionType = CompetitionType.Karma, Status = status,
                StartDate = now.AddHours(-1), EndDate = now.AddHours(1) };
            game.Participants.Add(new TournamentParticipant { AvatarId = player });
            return game;
        }
        var mine = Event(me, TournamentStatus.Active);
        var theirs = Event(other);
        var expired = Event(me);
        expired.EndDate = now;
        var eggs = Event(me);
        eggs.CompetitionType = CompetitionType.EggCollection;
        var missing = Event(me);
        missing.Participants = null;
        var games = new[] { mine, theirs, mine, expired, eggs, missing, Event(me, TournamentStatus.Cancelled) };
        Assert.Equal(new[] { mine.Id }, CompetitionManager.KarmaEntries(games, me, now));
        Assert.Equal(new[] { theirs.Id }, CompetitionManager.KarmaEntries(games, other, now));
        Assert.Empty(CompetitionManager.KarmaEntries(games, Guid.Empty, now));
        Assert.Empty(CompetitionManager.KarmaEntries(games, Guid.NewGuid(), now));
        Assert.Empty(CompetitionManager.KarmaEntries(games, me, mine.EndDate));
        Assert.Single(mine.Participants);
    }

    [Theory]
    [InlineData(CompetitionType.Karma)]
    [InlineData(CompetitionType.EggCollection)]
    public void ScheduleRetainsDatesWithoutPublishingTheRoster(CompetitionType type)
    {
        var row=new Tournament { Name="Spring", CompetitionType=type, CreatedBy=Guid.NewGuid(),
            StartDate=DateTime.UtcNow, EndDate=DateTime.UtcNow.AddDays(1), CurrentParticipants=1 };
        row.Participants.Add(new TournamentParticipant{AvatarId=Guid.NewGuid()});
        row.Metadata["private"]=row.CreatedBy;
        row.Matches.Add(new TournamentMatch());
        var card=CompetitionManager.ScheduleCard(row,type);
        Assert.Equal(type,card.CompetitionType);
        Assert.Equal(row.Id,card.Id);
        Assert.Equal(row.StartDate,card.StartDate);
        Assert.Equal(row.EndDate,card.EndDate);
        Assert.Equal(1,card.CurrentParticipants);
        Assert.Empty(card.Participants);
        Assert.Empty(card.Metadata);
        Assert.Empty(card.Matches);
        Assert.Equal(Guid.Empty,card.CreatedBy);
        Assert.Single(row.Participants);
        Assert.Single(row.Matches);
    }
}

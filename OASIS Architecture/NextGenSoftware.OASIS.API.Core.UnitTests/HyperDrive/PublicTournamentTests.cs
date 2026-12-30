using System;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using Xunit;

public class PublicTournamentTests
{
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

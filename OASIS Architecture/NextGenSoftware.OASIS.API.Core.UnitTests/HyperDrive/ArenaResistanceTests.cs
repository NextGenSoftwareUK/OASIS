using System;
using Xunit;
using Arena=NextGenSoftware.OASIS.API.Core.Managers.HarmonyArenaManager;

public class ArenaResistanceTests
{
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

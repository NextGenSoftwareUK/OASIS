using System;
using Xunit;
using Arena=NextGenSoftware.OASIS.API.Core.Managers.HarmonyArenaManager;

public class ArenaResistanceTests
{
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

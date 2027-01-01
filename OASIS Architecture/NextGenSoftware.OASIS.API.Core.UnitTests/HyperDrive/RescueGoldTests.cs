using System;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

public class RescueGoldTests
{
    readonly Guid hero=Guid.NewGuid(),friend=Guid.NewGuid(),session=Guid.NewGuid();

    [Theory]
    [InlineData("Practice",false,0)]
    [InlineData("Duel",true,0)]
    [InlineData("Restore",false,0)]
    [InlineData("Restore",true,25)]
    [InlineData("Rescue",false,10)]
    public void AwardsOnlyCooperativeVictories(string mode,bool restored,int expected)
    {
        var drop=RescueGold.ForVictory(hero,session,mode,true,false,10,0,new[]{hero,friend},restored);
        Assert.Equal(expected,drop.coins);
        Assert.Equal(expected==0,drop.receipt==Guid.Empty);
    }

    [Fact]
    public void EachParticipantHasOneStableReceiptPerRescue()
    {
        Guid Key(Guid actor,Guid match,params Guid[] team)=>
            RescueGold.ForVictory(actor,match,"Rescue",true,false,1,0,team,false).receipt;
        var first=Key(hero,session,hero,friend);
        Assert.NotEqual(Guid.Empty,first);
        Assert.Equal(first,Key(hero,session,friend,hero));
        Assert.NotEqual(first,Key(friend,session,hero,friend));
        Assert.NotEqual(first,Key(hero,Guid.NewGuid(),hero,friend));
        Assert.Equal(Guid.Empty,Key(hero,session,friend,Guid.NewGuid()));
        Assert.Equal(Guid.Empty,Key(hero,session,hero,hero));
        Assert.Equal(Guid.Empty,Key(hero,session,hero));
    }

    [Theory]
    [InlineData(false,false,10,0)]
    [InlineData(true,true,10,0)]
    [InlineData(true,false,0,0)]
    [InlineData(true,false,10,1)]
    public void RejectsUnfinishedAbandonedAndLostRescues(bool finished,bool left,int energy,int target)
    {
        Assert.Equal(0,RescueGold.ForVictory(hero,session,"Rescue",finished,left,energy,target,new[]{hero,friend},false).coins);
    }
}

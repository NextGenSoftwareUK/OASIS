using System;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OGEngine.Shared;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public class PetTalentTests
{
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
}
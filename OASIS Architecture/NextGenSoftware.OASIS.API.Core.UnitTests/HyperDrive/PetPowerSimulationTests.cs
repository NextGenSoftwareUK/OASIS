using System;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OGEngine.Shared;
namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public class PetPowerSimulationTests
{
    [Theory]
    [InlineData("Practice")]
    [InlineData("Rescue")]
    [InlineData("Restore")]
    public void AllRankPairsResolveAsPreviewed(string mode)
    {
        var now=DateTime.UtcNow;
        int count=0;
        for(int x=0;x<=3333;x++)
        {
            string skills=x.ToString("D4",System.Globalization.CultureInfo.InvariantCulture);
            if(!CompanionGuide.ValidTalents(skills,100)) continue;
            for(int y=0;y<=333;y++)
            {
                string spells=y.ToString("D3",System.Globalization.CultureInfo.InvariantCulture);
                if(!CompanionGuide.ValidMagic(spells,100)) continue;
                var m=new HarmonyArenaManager.Match {Mode=mode,Begun=true,Until=now.AddMinutes(1),Energy=70,Target=100};
                var team=new HarmonyArenaManager.Side {Owner=Guid.NewGuid(),Elements=new[]{"Fire"},Talents=new[]{skills},PetMagic=new[]{spells},Pets=new Guid[1]};
                m.Players.Add(team);
                if(mode!="Practice") m.Players.Add(new HarmonyArenaManager.Side{Owner=Guid.NewGuid()});
                team.PetCharges[0]="Pulse";
                var preview=HarmonyArenaManager.PetCast(m,0,now);
                if(preview==null){Assert.DoesNotContain("3",skills+spells);continue;}
                HarmonyArenaManager.Move(m,0,"PetCast",now);
                Assert.Equal(100-preview.Hit,m.Target);
                Assert.Equal(70+preview.Healing-preview.Reply,m.Energy);
                Assert.Contains(0,team.SpentPetMoves);
                Assert.False(team.PetCharges.ContainsKey(0));
                count++;
            }
        }
        Assert.Equal(7618,count);
    }
}

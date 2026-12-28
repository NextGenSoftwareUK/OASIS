using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using static NextGenSoftware.OASIS.API.Core.Managers.CompetitionManager;
using Newtonsoft.Json;
using Xunit;

public class RankedRoundTests
{
    [Fact]
    public async Task RankedHostCanRetryButPlayersCannotSupplyScores()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var now=DateTimeOffset.UtcNow;
            foreach(var game in new[]{CombatGame.ODoom,CombatGame.OQuake})
            {
                var id=Guid.NewGuid();
                var path=Path.Combine(folder.FullName,id+".round");
                var round=new ShooterRound(id,game,now.AddMinutes(-2),now,
                    new Dictionary<int,ShooterSeat>{{1,new(Guid.NewGuid(),Guid.Empty,0)}},
                    new[]{new ShooterDeath(Guid.NewGuid(),1,null,"Sentinel",now.AddSeconds(-1))},true,false);
                var json=JsonConvert.SerializeObject(round);
                File.WriteAllText(path,json);
                Assert.Equal("pending",await RankedRoundWorker.Import(path,now,_=>Task.FromResult(false)));
                Assert.True(File.Exists(path));
                Assert.Equal("saved",await RankedRoundWorker.Import(path,now,received=>{
                    Assert.Equal(game,received.Game);
                    Assert.Single(AdjudicateShooter(received,now).Credits);
                    return Task.FromResult(true);
                }));
                Assert.True(File.Exists(path+".saved"));
                foreach(var invalid in new[]{json.Replace("\"Game\":"+(int)game+",",""),
                    json.Replace(",\"Replay\":false",""),json.Insert(1,"\"Score\":999,"),JsonConvert.SerializeObject(round with{Replay=true}),
                    json.Replace(id.ToString(),Guid.NewGuid().ToString()),"{}"})
                {
                    File.WriteAllText(path,invalid);
                    Assert.Equal("invalid",await RankedRoundWorker.Import(path,now,_=>throw new Exception()));
                    File.Delete(path+".invalid");
                }
            }
        }
        finally { folder.Delete(true); }
    }
}

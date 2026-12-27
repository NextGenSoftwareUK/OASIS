using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using static NextGenSoftware.OASIS.API.Core.Managers.CompetitionManager;

var files=Directory.GetFiles(args[0],"*.round");
if(files.Length!=2) throw new Exception("Expected two native fixtures");
foreach(var path in files)
{
    var now=DateTimeOffset.UtcNow;
    var result=await RankedRoundWorker.Import(path,now,r=>{
        var match=AdjudicateShooter(r,now);
        var expected=Path.GetFileName(path).StartsWith("905617e2")?CombatGame.OQuake:CombatGame.ODoom;
        if(match.Game!=expected || match.Credits.Length!=2 ||
            match.Credits.Single(x=>x.Metric==CombatMetric.Monster).At.ToUnixTimeMilliseconds()!=1700000000123L ||
            match.Credits.Single(x=>x.Metric==CombatMetric.Frag).At.ToUnixTimeMilliseconds()!=1700000001234L)
            throw new Exception("Native scoring mismatch");
        Console.WriteLine(expected+" monster and frag passed");
        return Task.FromResult(true);
    });
    if(result!="saved") throw new Exception(result);
}

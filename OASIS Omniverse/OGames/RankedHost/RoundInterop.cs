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

var events=Directory.GetFiles(args[0],"*.rift").OrderBy(x=>x,StringComparer.Ordinal).ToArray();
if(events.Length!=6) throw new Exception("Expected six campaign events");
var book=new System.Collections.Generic.Dictionary<string,object>();
var clock=DateTimeOffset.UtcNow;
foreach(var file in events)
{
    var result=await RankedRoundWorker.ImportRift(file,clock,e=>{
        if(e.Step=="BlueOpened")
        {
            if(CrossTimeManager.CheckpointDecision(book,e)!="invalid") throw new Exception("Skipped relay");
            book["rift.relay"]="5";
            book["rift.replied"]=e.Started.ToUnixTimeMilliseconds().ToString();
        }
        if(e.Avatar!=Guid.Parse("3ccf9111-ea21-49d8-9113-e0ebbec84a1c") ||
            CrossTimeManager.CheckpointDecision(book,e)!="write")
            throw new Exception("Unexpected step "+e.Step);
        if(e.Step=="CellDefended" && (e.Finished-e.Started!=TimeSpan.FromMilliseconds(120500) ||
           CrossTimeManager.ValidCheckpoint(e with { Finished=e.Started.AddMilliseconds(119999) },clock)
           || CrossTimeManager.CheckpointDecision(book,e with {Step="Powered"})!="pending"))
            throw new Exception("Early power");
        book.Add("rift."+e.Step,e.Id.ToString("N"));
        book["rift.end"]=e.Finished.UtcDateTime.Ticks.ToString();
        if(CrossTimeManager.CheckpointDecision(book,e)!="saved" ||
           CrossTimeManager.CheckpointDecision(book,e with {Id=Guid.NewGuid()})!="duplicate" ||
           CrossTimeManager.LatestCheckpoint(book)!=e.Step) throw new Exception("Retry mismatch");
        return Task.FromResult("saved");
    });
    if(result!="saved" || !File.Exists(file+".saved")) throw new Exception(result);
}
Console.WriteLine("Defence, power, escape, blue door and displacement passed");

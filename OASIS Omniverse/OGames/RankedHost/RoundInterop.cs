using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using static NextGenSoftware.OASIS.API.Core.Managers.CompetitionManager;

if(args.Length is 2 or 3 && args[1]=="--beam")
{
    var file=Directory.GetFiles(args[0],"*.beam").Single();
    var capsule=new CrossTimeManager.Gate{Keeper=Guid.NewGuid(),Guide=Guid.Parse("22222222-2222-4222-8222-222222222222"),
        Landmark="park",Stage="Bloom",FernRescued=true,GuideAtRescue=true};
    var tower=new ParkStarTower{PlaceId="park",Level=1};
    var state=await RankedRoundWorker.ImportBeam(file,mail=>Task.FromResult(CrossTimeManager.Land(tower,capsule,mail)));
    string kind=args.Length==3?args[2]:"Dino";
    bool landed=kind switch {
        "SurgeCrystal" or "AtlanteanCore"=>tower.Stones.Single().Value.Kind==kind && tower.Stones.Single().Value.North==24,
        "Ammo"=>tower.Cargo.Single().Value.Kind==kind && tower.Cargo.Single().Value.North==24,
        "Dino"=>tower.Support["Dino"].North==24 && tower.GuardPower==1,
        _=>false
    };
    if(state!="saved" || !landed) throw new Exception("Beam did not land");
    Console.WriteLine(kind+" landed at the 30 metre limit");
    return;
}

if(args.Length==2 && args[1]=="--crystal")
{
    var file=Directory.GetFiles(args[0],"*.crystal").Single();
    var guide=Guid.Parse("22222222-2222-4222-8222-222222222222");
    var capsule=new CrossTimeManager.Gate{Keeper=Guid.NewGuid(),Guide=guide,Landmark="park",Stage="Buried",
        FernRescued=true,GuideAtRescue=true};
    var tower=new ParkStarTower{PlaceId="park"};
    Task<string> Receive(CrossTimeManager.CrystalDelivery mail)=>Task.FromResult(CrossTimeManager.Deliver(tower,capsule,mail));
    if(await RankedRoundWorker.ImportCrystal(file,Receive)!="pending" || !File.Exists(file))
        throw new Exception("Unrecovered crystal was not retained");
    capsule.Stage="Bloom";
    if(await RankedRoundWorker.ImportCrystal(file,Receive)!="saved" || tower.Deliveries.Count!=1 ||
        !File.Exists(file+".saved")) throw new Exception("Crystal delivery failed");
    Console.WriteLine("One World crystal reached the park once");
    return;
}

if(args.Length==2 && args[1]=="--seat")
{
    var path=Directory.GetFiles(args[0],"*.seat").Single();
    var code=Path.GetFileNameWithoutExtension(path);
    var player=Guid.Parse("7e01a97d-77b4-40d4-b7ee-ec4319107ad7");
    var time=DateTimeOffset.FromUnixTimeSeconds(long.Parse(File.ReadAllText(path).Split(' ')[1]));
    bool Link(Guid id,int elapsed,bool allowed=true,string input=null)=>
        RankedRoundWorker.PairSeatIn(args[0],id,input??code,time.AddSeconds(elapsed),_=>allowed,3);
    if(Link(player,0,false) || Link(Guid.Empty,0) || Link(player,-1) || Link(player,120) ||
        Link(player,0,true,"../"+code) || Link(player,0,true,"00000000000000000000") ||
        !Link(player,1) || !Link(player,2) || Link(Guid.NewGuid(),2) ||
        File.ReadAllText(path+".claim")!=player.ToString("D")+(File.ReadAllText(path).StartsWith("OQUAKE2 ")?"3":"")) throw new Exception("Seat ownership mismatch");
    if(RankedRoundWorker.PairSeatIn(args[0],player,code,time,_=>true,4,"ODOOM"))
        throw new Exception("Cross-game Quake link");
    for(int stage=3;stage<=7;stage++)
    {
        string labCode=Guid.NewGuid().ToString("N").Substring(0,20);
        var lab=Path.Combine(args[0],labCode+".seat");
        File.WriteAllText(lab,"ODOOM1 "+time.ToUnixTimeSeconds());
        bool Pair(string game)=>RankedRoundWorker.PairSeatIn(args[0],player,labCode,time,_=>true,stage,game);
        if(Pair(null) || Pair("OQUAKE") || Pair("unknown") || Pair("ODOOM")!=(stage>=4) ||
           (stage<4 ? File.Exists(lab+".claim") : File.ReadAllText(lab+".claim")!=player.ToString("D")+stage))
            throw new Exception("Wrong Delta Labs seat or campaign stage");
        File.Delete(lab+".claim");
        File.Delete(lab);
    }
    var orphan=Path.Combine(args[0],Guid.NewGuid().ToString("N").Substring(0,20)+".seat.claim");
    File.WriteAllText(orphan,player.ToString());
    File.SetLastWriteTimeUtc(orphan,DateTime.UtcNow.AddMinutes(-10));
    RankedRoundWorker.ExpireSeatFiles(args[0],DateTimeOffset.UtcNow);
    if(File.Exists(orphan) || !File.Exists(path+".claim")) throw new Exception("Seat cleanup mismatch");
    Console.WriteLine("WEB4 eligibility, age, single claim and retry checks passed");
    return;
}
if(args.Length==2 && (args[1]=="--lab" || args[1]=="--doom-sprint"))
{
    async Task<string> WaitFor(string pattern)
    {
        var deadline=DateTime.UtcNow.AddSeconds(10);
        while(DateTime.UtcNow<deadline)
        {
            string file=Directory.EnumerateFiles(args[0],pattern).SingleOrDefault();
            if(file!=null) return file;
            await Task.Delay(20);
        }
        throw new TimeoutException(pattern);
    }
    var code=Path.GetFileNameWithoutExtension(await WaitFor("*.seat"));
    var id=Guid.NewGuid();
    if(args[1]=="--doom-sprint")
    {
        var when=DateTimeOffset.UtcNow;
        if(RankedRoundWorker.PairSeatIn(args[0],id,code,when,_=>true,0,"OQUAKE") ||
           !RankedRoundWorker.PairSeatIn(args[0],id,code,when,_=>true,0,"ODOOM"))
            throw new Exception("Sprint pairing failed");
        var receipt=await RankedRoundWorker.Import(await WaitFor("*.round"),when,r=>{
            var match=AdjudicateShooter(r,when);
            if(match.Game!=CombatGame.ODoom || match.Credits.Length!=2 ||
               match.Credits.Any(c=>c.Actor!=id || c.Metric!=CombatMetric.Monster || c.Species!="Imp"))
                throw new Exception("Unexpected sprint score");
            return Task.FromResult(true);
        });
        if(receipt!="saved") throw new Exception(receipt);
        Console.WriteLine("ODOOM solo sprint passed");
        return;
    }
    if(!RankedRoundWorker.PairSeatIn(args[0],id,code,DateTimeOffset.UtcNow,_=>true,4,"ODOOM"))
        throw new Exception("Station pairing failed");
    var history=new System.Collections.Generic.Dictionary<string,object>();
    foreach(string prior in new[]{"CellDefended","Powered","Escaped"})
        history.Add("rift."+prior,Guid.NewGuid().ToString("N"));
    history["rift.end"]=DateTime.UtcNow.AddMinutes(-1).Ticks.ToString();
    int count=0;
    foreach(string step in new[]{"BlueDoor","BlueOpened","BlueOpened","Displaced"})
    {
        string path=await WaitFor("*.rift");
        var status=await RankedRoundWorker.ImportRift(path,DateTimeOffset.UtcNow,e=>{
            if(e.Step!=step || e.Avatar!=id || e.Game!="ODOOM") throw new Exception("Wrong lab event");
            var decision=CrossTimeManager.CheckpointDecision(history,e);
            if(count==1 && decision=="invalid")
            {
                history["rift.relay"]="5";
                history["rift.replied"]=(e.Started.ToUnixTimeMilliseconds()+1).ToString();
                return Task.FromResult("invalid");
            }
            if(decision!="write") throw new Exception(decision);
            history.Add("rift."+step,e.Id.ToString("N"));
            history["rift.end"]=e.Finished.UtcDateTime.Ticks.ToString();
            return Task.FromResult("saved");
        });
        if(status!=(count==1?"invalid":"saved")) throw new Exception(step+" "+status);
        count++;
    }
    return;
}
if(args.Length==2 && args[1]=="--relay")
{
    var history=new System.Collections.Generic.Dictionary<string,object>();
    foreach(var step in new[]{"CellDefended","Powered","Escaped"})
    {
        var until=DateTime.UtcNow.AddSeconds(15);
        while(!Directory.EnumerateFiles(args[0],"*.rift").Any() && DateTime.UtcNow<until)
            await Task.Delay(20);
        string file=Directory.EnumerateFiles(args[0],"*.rift").Single();
        var outcome=await RankedRoundWorker.ImportRift(file,DateTimeOffset.UtcNow,e=>{
            if(e.Step!=step || e.Avatar!=Guid.Parse("3ccf9111-ea21-49d8-9113-e0ebbec84a1c") ||
                CrossTimeManager.CheckpointDecision(history,e)!="write") throw new Exception("Wrong relay event");
            history.Add("rift."+e.Step,e.Id.ToString("N"));
            history["rift.end"]=e.Finished.UtcDateTime.Ticks.ToString();
            return Task.FromResult("saved");
        });
        if(outcome!="saved") throw new Exception(outcome);
        Console.WriteLine(step+" saved.");
    }
    return;
}
var files=Directory.GetFiles(args[0],"*.round");
if(files.Length!=2) throw new Exception("Expected two native fixtures");
if(args.Length==2 && args[1]=="--quake")
{
    int quakeEvents=0;
    foreach(var path in files)
    {
        var now=DateTimeOffset.UtcNow;
        var status=await RankedRoundWorker.Import(path,now,r=>{
            var match=AdjudicateShooter(r,now);
            var owner=Guid.Parse(match.Roster.Count==2?"77a2154a-9bf2-4cf4-a758-15312018a44e":"67a2154a-9bf2-4cf4-a758-15312018a44e");
            if(match.Game!=CombatGame.OQuake || match.Credits.Any(c=>c.Actor!=owner) ||
                match.Credits.Count(c=>c.Metric==CombatMetric.Monster && c.Species=="monster_test")!=match.Roster.Count ||
                match.Credits.Count(c=>c.Metric==CombatMetric.Frag)!=match.Roster.Count-1)
                throw new Exception("Unexpected server score");
            quakeEvents+=match.Credits.Length;
            return Task.FromResult(true);
        });
        if(status!="saved") throw new Exception(status);
    }
    if(quakeEvents!=4) throw new Exception("Missing ranked events");
    Console.WriteLine("OQUAKE server scoring passed: one frag, three monster credits, two rosters.");
    return;
}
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

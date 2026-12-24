using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Gardens;

public class GardenLocation
{
    public double Latitude {get;set;}
    public double Longitude {get;set;}
    public DateTime ObservedUtc {get;set;}
}
public sealed class PlantSeedRequest:GardenLocation
{
    public Guid OperationId {get;set;}
    public string SpeciesId {get;set;}
    public string ParkId {get;set;}
}
public sealed class GardenActionRequest:GardenLocation
{
    public string Action {get;set;}
}
public sealed class GardenRewardDelivery
{
    public int Pending {get;set;}
    public string Message {get;set;}
}

/// <summary>Shared gardening aggregates (gardeners, plants, care visits, reward outbox) are holons. A gameplay action and its
/// reward outbox row commit together in ONE native unit of work with revision conditions, so concurrent replicas can neither
/// double-spend water or seeds nor lose a reward. An outbox credit is acknowledged only after the idempotent Karma ledger has committed.</summary>
public sealed class GardenService
{
    private const string GardenerKind="garden.gardener",PlantKind="garden.plant",CareKind="garden.care",RewardKind="garden.reward",LeaseKind="garden.lease";
    private const string Pending="pending",Credited="credited";
    private readonly OurWorldHolonStore store;
    private readonly WorldscapePlaceCatalogue places;
    private readonly Func<string,double,double,CancellationToken,Task<WorldscapePlace>> resolve;
    private readonly Func<Guid,Guid,Guid,int,string,DateTime,Task<NextGenSoftware.OASIS.Common.OASISResult<long>>> credit;
    public GardenService(IConfiguration configuration,WorldscapePlaceCatalogue places,OurWorldHolonStore store)
    {
        this.store=store;this.places=places;
        GardenRules.Configure(configuration.GetSection("Gardens:Species").Get<SeedSpecies[]>());
        resolve=async(id,lat,lon,t)=>{var place=await places.Resolve(id,lat,lon,t);await OsmPlaceGeometry.Enrich(place,t);return place;};
        credit=(a,o,p,n,d,t)=>KarmaManager.Instance.CreditGardenRewardAsync(a,o,p,n,d,t);
    }
    public GardenService(OurWorldHolonStore store,
        Func<string,double,double,CancellationToken,Task<WorldscapePlace>> resolver,
        Func<Guid,Guid,Guid,int,string,DateTime,Task<NextGenSoftware.OASIS.Common.OASISResult<long>>> credit)
    {this.store=store;resolve=resolver;this.credit=credit;}

    private static string Actor(Guid actor)=>actor.ToString("D");
    private static string Day=>GardenRules.Day(DateTime.UtcNow);
    private Guid GardenerId(Guid actor)=>store.IdFor(GardenerKind,Actor(actor));
    private Guid CareId(Guid actor,string plant,string day)=>store.IdFor(CareKind,Actor(actor)+":"+plant+":"+day);
    private Guid MatureId(Guid actor,string plant)=>store.IdFor(CareKind,"mature:"+Actor(actor)+":"+plant);
    private Guid LeaseId(Guid actor)=>store.IdFor(LeaseKind,Actor(actor));
    private static Guid? PlantGuid(string plantId)=>Guid.TryParse(plantId,out var id)?id:null;
    private static string Seed(string species)=>"seed_"+species;
    private static void Location(GardenLocation location)
    {
        if(location==null)throw new ArgumentException("Location is required.");
        GardenRules.ValidateObservation(location.ObservedUtc,DateTime.UtcNow);
        WorldscapePlaceCatalogue.ValidateCoordinates(location.Latitude,location.Longitude);
    }

    /// <summary>The gardener aggregate for this avatar: created on first use with one starter packet per species, topped up with a full can each new UTC day.</summary>
    private async Task<Holon> Gardener(OurWorldHolonStore.HolonUnit unit,Guid actor,CancellationToken token)
    {
        var gardener=await unit.Find(GardenerId(actor),GardenerKind,token);
        if(gardener==null)
        {
            gardener=unit.New(GardenerKind,GardenerId(actor));
            gardener.Set("avatar",Actor(actor));gardener.Set("waterDay",Day);gardener.Set("water",GardenRules.WaterCapacity);
            foreach(var species in GardenRules.Species)gardener.Set(Seed(species.Id),1);
            unit.Add(gardener);
            return gardener;
        }
        if(gardener.Str("waterDay")!=Day){gardener.Set("waterDay",Day);gardener.Set("water",GardenRules.WaterCapacity);unit.Update(gardener);}
        return gardener;
    }
    private static void Spend(Holon gardener,string key,int by)=>gardener.Set(key,gardener.Int(key)+by);
    private static void MarkChanged(OurWorldHolonStore.HolonUnit unit,Holon holon){unit.Update(holon);}

    private Holon NewReward(OurWorldHolonStore.HolonUnit unit,Guid actor,Guid plant,int amount,string description)
    {
        // The reward identity is server-generated from the committed gameplay action, never a client reward amount.
        var reward=unit.New(RewardKind,Guid.NewGuid());
        reward.Set("avatar",Actor(actor));reward.Set("plant",plant.ToString("D"));reward.Set("amount",amount);reward.Set("description",description);
        reward.Set("at",DateTime.UtcNow);reward.Set("state",Pending);
        return unit.Add(reward);
    }

    public async Task<object> Wallet(Guid actor,CancellationToken token)
    {
        var gardener=await store.Run(async unit=>
        {
            var g=await Gardener(unit,actor,token);await unit.Commit(token);
            return(Water:g.Int("water"),Seeds:GardenRules.Species.ToDictionary(s=>s.Id,s=>g.Int(Seed(s.Id))));
        },token);
        var delivery=await Settle(actor,token);
        return new{Water=gardener.Water,Capacity=GardenRules.WaterCapacity,Reset="Daily at 00:00 UTC",
            Seeds=gardener.Seeds,PendingKarma=delivery.Pending,RewardMessage=delivery.Message};
    }

    public async Task<object> Plant(Guid actor,PlantSeedRequest request,CancellationToken token)
    {
        if(request==null)throw new ArgumentException("A planting request is required.");
        WorldscapePlaceCatalogue.ValidateCoordinates(request.Latitude,request.Longitude);var species=GardenRules.Get(request.SpeciesId);
        if(request.OperationId==Guid.Empty)throw new ArgumentException("A planting operation ID is required.");
        string id=request.OperationId.ToString("D");
        bool exists;
        using(var probe=store.Begin())exists=await probe.Find(request.OperationId,PlantKind,token)!=null;
        if(!exists)
        {
            Location(request);
            var park=await resolve(request.ParkId,request.Latitude,request.Longitude,token);
            if(park.Category!="Park"&&park.Category!="Forest"&&park.Category!="Woodland")throw new ArgumentException("Plant seeds in a park or nature area.");
            if(WorldscapePlaceCatalogue.DistanceToPlace(park,request.Latitude,request.Longitude)>15)
                throw new ArgumentException("Move inside the selected park before planting.");
            // Planting, the spent seed and the reward outbox row commit together; a replay that lost the race finds the plant and does nothing.
            await store.Run(async unit=>
            {
                if(await unit.Find(request.OperationId,PlantKind,token)!=null)return true;
                var gardener=await Gardener(unit,actor,token);
                if(gardener.Int(Seed(species.Id))<1){if(await unit.Find(request.OperationId,PlantKind,token)!=null)return true;throw new InvalidOperationException("You have no seeds of this species. Mature plants give their helpers another seed.");}
                Spend(gardener,Seed(species.Id),-1);if(!gardener.IsNewHolon)MarkChanged(unit,gardener);
                var plant=unit.New(PlantKind,request.OperationId);
                plant.Set("owner",Actor(actor));plant.Set("species",species.Id);plant.Set("speciesName",species.Name);plant.Set("growthDays",species.GrowthDays);
                plant.Set("careRequired",species.CareRequired);plant.Set("matureKarma",species.MatureKarma);plant.Set("questId",species.QuestId??"");
                plant.Set("park",park.Id);plant.Set("parkName",park.Name);plant.Set("latitude",request.Latitude);plant.Set("longitude",request.Longitude);
                plant.Set("plantedUtc",DateTime.UtcNow);plant.Set("water",0);plant.Set("love",0);
                unit.Add(plant);
                NewReward(unit,actor,request.OperationId,GardenRules.PlantKarma,"Planted "+species.Name+" at "+park.Name);
                await unit.Commit(token);
                return true;
            },token);
        }
        Holon saved;
        using(var read=store.Begin())saved=await read.Find(request.OperationId,PlantKind,token)??throw new InvalidOperationException("That planting operation could not be read back.");
        if(saved.Str("owner")!=Actor(actor)||saved.Str("species")!=species.Id||saved.Str("park")!=request.ParkId)
            throw new InvalidOperationException("That planting operation belongs to a different request.");
        if(WorldscapePlaceCatalogue.Distance(saved.Dbl("latitude"),saved.Dbl("longitude"),request.Latitude,request.Longitude)>1)
            throw new InvalidOperationException("That planting operation was recorded at a different location.");
        var delivery=await Settle(actor,token);return new{Plant=View(saved),PendingKarma=delivery.Pending,RewardMessage=delivery.Message};
    }

    public async Task<object> Locations(string category,double latitude,double longitude,CancellationToken token)
    {
        if(category!="Park"&&category!="River"&&category!="Stream")throw new ArgumentException("Choose a park, river or stream.");
        var rows=(await places.Search(category,latitude,longitude,token)).Take(5).ToArray();
        foreach(var row in rows){await OsmPlaceGeometry.Enrich(row,token);row.DistanceMetres=WorldscapePlaceCatalogue.DistanceToPlace(row,latitude,longitude);}
        return rows.OrderBy(p=>p.DistanceMetres).ToArray();
    }
    private static void Near(Holon plant,GardenLocation location)
    {
        if(WorldscapePlaceCatalogue.Distance(plant.Dbl("latitude"),plant.Dbl("longitude"),location.Latitude,location.Longitude)>30)
            throw new ArgumentException("Move within 30 metres of this seed.");
    }
    private static async Task<Holon> Seed(OurWorldHolonStore.HolonUnit unit,string plantId,CancellationToken token)
        =>(PlantGuid(plantId) is {} id?await unit.Find(id,PlantKind,token):null)??throw new ArgumentException("Seed not found.");

    public async Task<object> BeginVisit(Guid actor,string plantId,GardenLocation location,CancellationToken token)
    {
        Location(location);
        var visit=await store.Run(async unit=>
        {
            var plant=await Seed(unit,plantId,token);Near(plant,location);
            string day=Day;var care=await unit.Find(CareId(actor,plantId,day),CareKind,token);
            if(care==null)
            {
                care=unit.New(CareKind,CareId(actor,plantId,day));
                care.Set("avatar",Actor(actor));care.Set("plant",plantId);care.Set("day",day);care.Set("startedUtc",DateTime.UtcNow);
                care.Set("expiresUtc",DateTime.UtcNow.AddMinutes(30));care.Set("water",false);care.Set("love",false);care.Set("closed",false);
                unit.Add(care);await unit.Commit(token);
            }
            return care;
        },token);
        return new{Watered=visit.Bool("water"),Loved=visit.Bool("love"),
            CanCare=!visit.Bool("closed")&&visit.Utc("expiresUtc")>DateTime.UtcNow,
            ExpiresUtc=visit.Utc("expiresUtc"),Message="One care visit per seed each UTC day; Water and Give love are both available during this visit."};
    }

    public async Task<object> CareFor(Guid actor,string plantId,GardenActionRequest request,CancellationToken token)
    {
        Location(request);GardenRules.ValidateAction(request.Action);
        await store.Run(async unit=>
        {
            var plant=await Seed(unit,plantId,token);Near(plant,request);
            var visit=await unit.Find(CareId(actor,plantId,Day),CareKind,token)
                ??throw new InvalidOperationException("Open Water Seed to begin today's care visit.");
            if(visit.Bool(request.Action))return true; // Acknowledged replay never spends water or grants again.
            if(visit.Bool("closed")||visit.Utc("expiresUtc")<=DateTime.UtcNow)throw new InvalidOperationException("Today's visit has ended. Come back tomorrow.");
            var gardener=await Gardener(unit,actor,token);
            if(request.Action=="water"){
                if(gardener.Int("water")<=0)throw new InvalidOperationException("Your watering can is empty. Refill near a river or stream, or return after the daily reset.");
                Spend(gardener,"water",-1);
            }
            if(!gardener.IsNewHolon)unit.Update(gardener);
            visit.Set(request.Action,true);plant.Set(request.Action,plant.Int(request.Action)+1);
            unit.Update(visit);unit.Update(plant);
            NewReward(unit,actor,plant.Id,GardenRules.CareKarma,
                (request.Action=="water"?"Watered ":"Gave love to ")+SpeciesFor(plant).Name+" at "+plant.Str("parkName"));
            await unit.Commit(token);
            return true;
        },token);
        var delivery=await Settle(actor,token);return new{Plant=View(await Read(plantId,token)),PendingKarma=delivery.Pending,RewardMessage=delivery.Message};
    }
    private async Task<Holon> Read(string plantId,CancellationToken token)
    {
        using var unit=store.Begin();return await Seed(unit,plantId,token);
    }
    public Task CloseVisit(Guid actor,string plantId,CancellationToken token)
        =>store.Run(async unit=>
        {
            var visit=await unit.Find(CareId(actor,plantId,Day),CareKind,token);
            if(visit==null||visit.Bool("closed"))return true;
            visit.Set("closed",true);unit.Update(visit);await unit.Commit(token);return true;
        },token);
    public async Task<object> Refill(Guid actor,string waterId,GardenLocation location,CancellationToken token)
    {
        Location(location);var water=await resolve(waterId,location.Latitude,location.Longitude,token);
        if((water.Category!="River"&&water.Category!="Stream")||WorldscapePlaceCatalogue.DistanceToPlace(water,location.Latitude,location.Longitude)>30)
            throw new ArgumentException("Move near a mapped river or stream to refill your can.");
        await store.Run(async unit=>
        {
            var g=await Gardener(unit,actor,token);g.Set("water",GardenRules.WaterCapacity);
            if(!g.IsNewHolon)unit.Update(g);
            await unit.Commit(token);return true;
        },token);
        return await Wallet(actor,token);
    }

    public async Task<object> MatureReward(Guid actor,string plantId,GardenLocation location,CancellationToken token)
    {
        Location(location);
        bool awarded=false;
        await store.Run(async unit=>
        {
            awarded=false;
            var plant=await Seed(unit,plantId,token);Near(plant,location);
            var species=SpeciesFor(plant);
            if(Progress(plant)<1)throw new InvalidOperationException("This plant is still growing.");
            string avatar=Actor(actor);
            bool helper=plant.Str("owner")==avatar||(await unit.Query(row=>CosmicQueryMetadata.Value<string>(row,OurWorldHolonStore.KindKey)==CareKind
                &&CosmicQueryMetadata.Value<string>(row,"avatar")==avatar&&CosmicQueryMetadata.Value<string>(row,"plant")==plantId,token))
                .Any(v=>v.Bool("water")||v.Bool("love"));
            if(!helper)throw new InvalidOperationException("Help this plant before claiming its thank-you reward.");
            var claimId=MatureId(actor,plantId);
            if(await unit.Find(claimId,CareKind,token)!=null)return true;
            var claim=unit.New(CareKind,claimId);
            claim.Set("avatar",avatar);claim.Set("plant",plantId);claim.Set("matureClaim",true);claim.Set("startedUtc",DateTime.UtcNow);
            unit.Add(claim);
            var g=await Gardener(unit,actor,token);Spend(g,Seed(species.Id),1);if(!g.IsNewHolon)unit.Update(g);
            NewReward(unit,actor,plant.Id,species.MatureKarma,"Thank-you from mature "+species.Name+" at "+plant.Str("parkName"));
            await unit.Commit(token);awarded=true;return true;
        },token);
        var delivery=await Settle(actor,token);var species2=SpeciesFor(await Read(plantId,token));
        return new{Message=awarded?"Thank you for helping me grow! Take this seed and share the love.":"Thank you for visiting again! You have already received my gift.",Karma=awarded?species2.MatureKarma:0,Seed=species2.Id,SeedAwarded=awarded,QuestId=species2.QuestId,PendingKarma=delivery.Pending,RewardMessage=delivery.Message};
    }
    private static SeedSpecies SpeciesFor(Holon p)=>new(){Id=p.Str("species"),Name=p.Str("speciesName"),GrowthDays=p.Int("growthDays"),CareRequired=p.Int("careRequired"),MatureKarma=p.Int("matureKarma"),QuestId=string.IsNullOrEmpty(p.Str("questId"))?null:p.Str("questId")};
    private static double Progress(Holon p)=>GardenRules.Progress(SpeciesFor(p),p.Utc("plantedUtc"),DateTime.UtcNow,p.Int("water"),p.Int("love"));
    private static object View(Holon p)=>new{Id=p.Id.ToString("D"),OwnerId=p.Str("owner"),SpeciesId=p.Str("species"),
        Name=p.Str("speciesName"),ParkName=p.Str("parkName"),Latitude=p.Dbl("latitude"),Longitude=p.Dbl("longitude"),
        PlantedUtc=p.Utc("plantedUtc"),Water=p.Int("water"),Love=p.Int("love"),Progress=Progress(p),Stage=GardenRules.Stage(Progress(p))};

    /// <summary>Plants within 2 km, nearest first, one page at a time. The radius is the native COSMIC geo predicate.</summary>
    public async Task<object> Nearby(double latitude,double longitude,CancellationToken token,int offset=0,int limit=200)
    {
        WorldscapePlaceCatalogue.ValidateCoordinates(latitude,longitude);
        if(offset<0||limit<1||limit>500)throw new ArgumentException("Invalid page: offset from 0, limit from 1 to 500.");
        using var unit=store.Begin();
        var rows=await unit.Query(row=>CosmicQueryMetadata.Value<string>(row,OurWorldHolonStore.KindKey)==PlantKind
            &&CosmicQueryGeo.WithinKilometres(CosmicQueryMetadata.Value<double>(row,"latitude"),CosmicQueryMetadata.Value<double>(row,"longitude"),latitude,longitude,2),token);
        return GeoHelper.OrderByDistance(rows,latitude,longitude,p=>(p.Dbl("latitude"),p.Dbl("longitude"))).Skip(offset).Take(limit).Select(p=>View(p.Item)).ToArray();
    }

    public async Task<object> History(Guid actor,int offset,CancellationToken token)
    {
        if(offset<0)throw new ArgumentException("Invalid history page.");var delivery=await Settle(actor,token);
        string avatar=Actor(actor);
        using var unit=store.Begin();
        var helped=(await unit.Query(row=>CosmicQueryMetadata.Value<string>(row,OurWorldHolonStore.KindKey)==CareKind&&CosmicQueryMetadata.Value<string>(row,"avatar")==avatar,token))
            .Where(c=>c.Bool("water")||c.Bool("love")||c.Bool("matureClaim")).ToList();
        var plants=new Dictionary<Guid,Holon>();
        foreach(var plant in await unit.Query(row=>CosmicQueryMetadata.Value<string>(row,OurWorldHolonStore.KindKey)==PlantKind&&CosmicQueryMetadata.Value<string>(row,"owner")==avatar,token))plants[plant.Id]=plant;
        foreach(var chunk in helped.Select(h=>PlantGuid(h.Str("plant"))).Where(g=>g.HasValue).Select(g=>g.Value).Distinct().Where(g=>!plants.ContainsKey(g)).Chunk(100))
            foreach(var plant in await unit.Query(row=>chunk.Contains(row.Id),token))if(plant.IsLoadedKind(PlantKind))plants[plant.Id]=plant;
        var ordered=plants.Values.OrderByDescending(p=>p.Utc("plantedUtc")).ToList();
        long total=ordered.Count;var page=ordered.Skip(offset).Take(50).ToList();
        var rewards=(await unit.Query(row=>CosmicQueryMetadata.Value<string>(row,OurWorldHolonStore.KindKey)==RewardKind&&CosmicQueryMetadata.Value<string>(row,"avatar")==avatar,token))
            .Where(r=>page.Any(p=>p.Id.ToString("D")==r.Str("plant"))).ToList();
        return new{Items=page.Select(p=>{string pid=p.Id.ToString("D");return new{Plant=View(p),Karma=rewards.Where(r=>r.Str("plant")==pid).Sum(r=>r.Int("amount")),
            PendingKarma=rewards.Where(r=>r.Str("plant")==pid&&r.Str("state")!=Credited).Sum(r=>r.Int("amount")),
            CareHistory=helped.Where(v=>v.Str("plant")==pid).OrderByDescending(v=>v.Utc("startedUtc")).Select(v=>new{VisitedUtc=v.Utc("startedUtc"),Watered=v.Bool("water"),Loved=v.Bool("love"),MatureReward=v.Bool("matureClaim")}).ToArray()};}).ToArray(),
            Total=total,NextOffset=offset+50<total?(int?)(offset+50):null,RewardMessage=delivery.Message};
    }

    private async Task<int> PendingAmount(Guid actor,CancellationToken token)
    {
        string avatar=Actor(actor);using var unit=store.Begin();
        return(await unit.Query(row=>CosmicQueryMetadata.Value<string>(row,OurWorldHolonStore.KindKey)==RewardKind&&CosmicQueryMetadata.Value<string>(row,"avatar")==avatar
            &&CosmicQueryMetadata.Value<string>(row,"state")==Pending,token)).Sum(r=>r.Int("amount"));
    }

    /// <summary>Delivers this gardener's pending Karma. A per-gardener lease holon (revision-checked, six minutes, renewed before each
    /// credit) keeps replicas from working the same outbox at once; the Karma ledger is idempotent by reward id, so a lapsed lease can
    /// at worst repeat an acknowledged credit, never double it.</summary>
    public async Task<GardenRewardDelivery> Settle(Guid actor,CancellationToken token)
    {
        string holder=Guid.NewGuid().ToString("D");
        // Nothing to deliver: no lease is taken, so a wallet view writes nothing.
        if(await PendingAmount(actor,token)==0)return new(){Pending=0};
        try
        {
            await store.Run(async unit=>
            {
                var lease=await unit.Find(LeaseId(actor),LeaseKind,token);
                if(lease!=null&&!string.IsNullOrEmpty(lease.Str("holder"))&&lease.Utc("until")>DateTime.UtcNow)throw new LeaseHeldException();
                if(lease==null){lease=unit.New(LeaseKind,LeaseId(actor));lease.Set("avatar",Actor(actor));unit.Add(lease);}
                else unit.Update(lease);
                lease.Set("holder",holder);lease.Set("until",DateTime.UtcNow.AddMinutes(6));
                await unit.Commit(token);return true;
            },token,attempts:1);
        }
        catch(Exception ex)when(ex is LeaseHeldException||ex is HolonConflictException)
        {return new(){Pending=await PendingAmount(actor,token),Message="Gardening rewards are being processed."};}
        try
        {
            List<Holon> pending;
            string avatar=Actor(actor);
            using(var read=store.Begin())
                pending=(await read.Query(row=>CosmicQueryMetadata.Value<string>(row,OurWorldHolonStore.KindKey)==RewardKind&&CosmicQueryMetadata.Value<string>(row,"avatar")==avatar
                    &&CosmicQueryMetadata.Value<string>(row,"state")==Pending,token)).OrderBy(r=>r.Utc("at")).Take(100).ToList();
            foreach(var reward in pending){
                await store.Run(async unit=>
                {
                    var lease=await unit.Find(LeaseId(actor),LeaseKind,token);
                    if(lease==null||lease.Str("holder")!=holder)throw new InvalidOperationException("Gardening reward credit ownership changed; the outbox remains pending.");
                    lease.Set("until",DateTime.UtcNow.AddMinutes(6));unit.Update(lease);await unit.Commit(token);return true;
                },token);
                var result=await credit(actor,reward.Id,Guid.Parse(reward.Str("plant")),reward.Int("amount"),reward.Str("description"),reward.Utc("at"));
                if(result.IsError)return new(){Pending=await PendingAmount(actor,token),Message="Your gardening actions are saved; Karma delivery is pending: "+result.Message};
                await store.Run(async unit=>
                {
                    var row=await unit.Find(reward.Id,RewardKind,token);
                    if(row==null||row.Str("state")==Credited)return true;
                    row.Set("state",Credited);unit.Update(row);await unit.Commit(token);return true;
                },token);
            }
            return new(){Pending=await PendingAmount(actor,token)};
        }
        finally
        {
            await store.Run(async unit=>
            {
                var lease=await unit.Find(LeaseId(actor),LeaseKind,token);
                if(lease==null||lease.Str("holder")!=holder)return true;
                lease.Set("holder","");lease.Set("until",DateTime.UnixEpoch);unit.Update(lease);await unit.Commit(token);return true;
            },CancellationToken.None);
        }
    }
    private sealed class LeaseHeldException:Exception{}

    // Where the last retry pass stopped. In memory only: losing it on a restart just starts again from the oldest reward.
    private DateTime retriedUpTo=DateTime.MinValue;

    /// <summary>Settles up to 20 gardeners with pending rewards, reading one page of the oldest rewards after the last pass
    /// rather than every pending one, so a reward that keeps failing cannot hold back the others.</summary>
    public async Task<int> RetryPending(CancellationToken token)
    {
        var page=await PendingPage(retriedUpTo,token);
        if(page.Count==0&&retriedUpTo!=DateTime.MinValue)page=await PendingPage(retriedUpTo=DateTime.MinValue,token);
        var actors=new HashSet<string>(StringComparer.Ordinal);
        foreach(var reward in page)
        {
            if(actors.Count==20&&!actors.Contains(reward.Str("avatar")))break;
            actors.Add(reward.Str("avatar"));retriedUpTo=reward.CreatedDate;
        }
        int pending=0;foreach(var actor in actors){var delivery=await Settle(Guid.Parse(actor),token);if(delivery.Pending>0)pending++;}return pending;
    }

    private async Task<IReadOnlyList<Holon>> PendingPage(DateTime after,CancellationToken token)
    {
        using var unit=store.Begin();
        return await unit.Oldest(row=>CosmicQueryMetadata.Value<string>(row,OurWorldHolonStore.KindKey)==RewardKind
            &&CosmicQueryMetadata.Value<string>(row,"state")==Pending,after,200,token);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

public sealed class PlaceVisitService
{
    private readonly WorldscapePlaceCatalogue catalogue;
    public PlaceVisitService(WorldscapePlaceCatalogue catalogue) { this.catalogue=catalogue; }
    public async Task<OASISResult<WorldscapePlace[]>> Nearby(string category,double latitude,double longitude,CancellationToken token)
    {
        try { return new() { Result=await catalogue.Search(category,latitude,longitude,token) }; }
        catch(Exception ex){return new(){IsError=true,Message="Nearby places could not be loaded: "+ex.Message};}
    }
    public Task<OASISResult<List<PlaceVisitRecord>>> Presence(Guid avatarId) => KarmaManager.Instance.GetActivePlaceVisitsAsync(avatarId);
    public async Task<OASISResult<object>> Visits([FromQuery]int offset=0,[FromQuery]int limit=50)
    {
        if(offset<0||limit<1||limit>100)return new(){IsError=true,Message="Invalid visit page."};
        var history=await KarmaManager.Instance.GetPlaceVisitsAsync(avatarId);
        if(history.IsError)return new(){IsError=true,Message=history.Message};
        return new(){IsWarning=history.IsWarning,Message=history.Message,Result=new{Items=history.Result.Skip(offset).Take(limit),Total=history.Result.Count,NextOffset=offset+limit<history.Result.Count?(int?)(offset+limit):null}};
    }
    public async Task<OASISResult<PlaceVisitRecord>> Observe(Guid avatarId, PlaceObservation observation, CancellationToken token)
    {
        try
        {
            if(observation==null||observation.Id==Guid.Empty||observation.ObservedUtc.Kind!=DateTimeKind.Utc||
                Math.Abs((DateTime.UtcNow-observation.ObservedUtc).TotalMinutes)>2)
                return new(){IsError=true,Message="A fresh location observation is required."};
            WorldscapePlaceCatalogue.ValidateCoordinates(observation.Latitude,observation.Longitude);
            var active = await KarmaManager.Instance.GetActivePlaceVisitsAsync(avatarId);
            if(active.IsError)return new(){IsError=true,Message=active.Message};
            var prior=active.Result.SingleOrDefault(p=>p.PlaceId==observation.PlaceId);
            var place=await catalogue.Resolve(observation.PlaceId,
                prior?.Latitude??observation.Latitude,prior?.Longitude??observation.Longitude,token);
            double distance=WorldscapePlaceCatalogue.DistanceToPlace(place,observation.Latitude,observation.Longitude);
            if(distance>50&&distance<100)return new(){Message="Between arrival and departure boundaries."};
            return await KarmaManager.Instance.ObservePlaceVisitAsync(avatarId,new PlaceVisitRecord {PlaceId=place.Id,Name=place.Name,Category=place.Category,
                Latitude=place.Latitude,Longitude=place.Longitude,OApp=observation.SourceApp},distance<=50,observation.Id);
        }
        catch(Exception ex){return new(){IsError=true,Message="Visit could not be recorded: "+ex.Message};}
    }
}

public sealed class PlaceObservation
{
    public Guid Id {get;set;}
    /// <summary>Caller-reported app label, not authenticated app identity. Omission preserves legacy Our World clients.</summary>
    public string SourceApp {get;set;} = "Our World";
    public string PlaceId {get;set;}
    public double Latitude {get;set;}
    public double Longitude {get;set;}
    public DateTime ObservedUtc {get;set;}
}

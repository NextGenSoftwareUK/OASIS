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
    readonly Microsoft.Extensions.Configuration.IConfiguration config;
    public PlaceVisitService(WorldscapePlaceCatalogue catalogue,Microsoft.Extensions.Configuration.IConfiguration config=null)
    {
        this.catalogue=catalogue;
        this.config=config;
    }

    public static string Partner(Microsoft.Extensions.Configuration.IConfiguration config,string placeId)
    {
        if(config==null || string.IsNullOrWhiteSpace(placeId)) return null;
        // Compare values rather than treating a caller's place ID as a configuration path.
        return config.GetSection("ActivityVenues").GetChildren()
            .FirstOrDefault(section=>section["PlaceId"]==placeId)?["AvatarId"];
    }
    public async Task<OASISResult<WorldscapePlace[]>> Nearby(string category,double latitude,double longitude,CancellationToken token)
    {
        try { return new() { Result=await catalogue.Search(category,latitude,longitude,token) }; }
        catch(Exception ex){return new(){IsError=true,Message="Nearby places could not be loaded: "+ex.Message};}
    }
    public Task<OASISResult<List<PlaceVisitRecord>>> Presence(Guid avatarId) => KarmaManager.Instance.GetActivePlaceVisitsAsync(avatarId);
    public async Task<OASISResult<object>> Visits(Guid avatarId, int offset, int limit)
    {
        if(offset<0||limit<1||limit>100)return new(){IsError=true,Message="Invalid visit page."};
        var history=await KarmaManager.Instance.GetPlaceVisitsAsync(avatarId);
        if(history.IsError)return new(){IsError=true,Message=history.Message};
        return new(){IsWarning=history.IsWarning,Message=history.Message,Result=new{Items=history.Result.Skip(offset).Take(limit),Total=history.Result.Count,NextOffset=offset+limit<history.Result.Count?(int?)(offset+limit):null}};
    }
    public static bool CanRescue(PlaceObservation observation, PlaceVisitRecord prior, WorldscapePlace place, double distance)
        => observation.RescueStegosaurus && !observation.WarmEggs && prior != null &&
           prior.PlaceId == place.Id && distance >= 0 && distance <= 50 && PetNest.Habitat(place.Category);

    public async Task<OASISResult<PlaceVisitRecord>> Observe(Guid avatarId, PlaceObservation observation, CancellationToken token)
    {
        try
        {
            if(observation==null||observation.Id==Guid.Empty||
                (observation.AdventureCheckIn && (!observation.ConfirmPresence || observation.WarmEggs || observation.RescueStegosaurus)) ||observation.ObservedUtc.Kind!=DateTimeKind.Utc||
                Math.Abs((DateTime.UtcNow-observation.ObservedUtc).TotalMinutes)>2)
                return new(){IsError=true,Message="A fresh location observation is required."};
            WorldscapePlaceCatalogue.ValidateCoordinates(observation.Latitude,observation.Longitude);
            // Ley contact is a warming observation only. It cannot create a visit,
            // award place Karma, or unlock outdoor-only activities.
            if(observation.WarmEggs && !observation.RescueStegosaurus && observation.PlaceId=="our-world:ley")
            {
                if(!StoryLeyLines.Contains(observation.Latitude,observation.Longitude))
                    return new(){IsError=true,Message="The ley line is out of range."};
                var warmed=await EggsManager.Instance.WarmNestsAsync(avatarId,true);
                if(warmed.IsError || !warmed.Result) return new(){IsError=true,Message="Could not warm eggs."};
                return new(){Result=new PlaceVisitRecord{Id=observation.Id,PlaceId=observation.PlaceId,Category="LeyLine",VisitedUtc=DateTime.UtcNow}};
            }
            var active = await KarmaManager.Instance.GetActivePlaceVisitsAsync(avatarId);
            if(active.IsError)return new(){IsError=true,Message=active.Message};
            var prior=active.Result.SingleOrDefault(p=>p.PlaceId==observation.PlaceId);
            var place=await catalogue.Resolve(observation.PlaceId,
                prior?.Latitude??observation.Latitude,prior?.Longitude??observation.Longitude,token);
            double distance=WorldscapePlaceCatalogue.DistanceToPlace(place,observation.Latitude,observation.Longitude);
            if(observation.ActivityPulse)
            {
                if(prior==null || observation.ConfirmPresence || observation.WarmEggs || observation.RescueStegosaurus || !(distance<=25))
                    return new(){IsError=true,Message="Move closer to the activity."};
                return await KarmaManager.Instance.RecordActivityAsync(avatarId,place.Id,place.Category,observation.ObservedUtc,Partner(config,place.Id)!=null);
            }
            if (observation.ConfirmPresence)
            {
                if (prior == null || distance > 50 || !PetNest.Habitat(place.Category) ||
                    observation.RescueStegosaurus || observation.WarmEggs ||
                    Math.Abs((DateTime.UtcNow-observation.ObservedUtc).TotalSeconds)>30)
                    return new(){ IsError=true, Message="Return to the nature area to continue." };
                return await KarmaManager.Instance.ConfirmPresenceAsync(avatarId, prior, observation.AdventureCheckIn);
            }
            if (observation.RescueStegosaurus)
            {
                if (!CanRescue(observation,prior,place,distance))
                    return new() { IsError=true, Message="Open the green portal in a nature area." };
                // One chapter reward per avatar, including retries after a lost response.
                var key = avatarId.ToByteArray();
                var chapter = new Guid("09db1f0c-b47e-4677-bcfe-ab964863d454").ToByteArray();
                for (int i=0; i<key.Length; i++) key[i] ^= chapter[i];
                var saved = await AvatarManager.Instance.AddItemToAvatarInventoryAsync(avatarId,
                    new NextGenSoftware.OASIS.API.Core.Objects.InventoryItem {
                        Name="Fern the Stegosaurus", GameSource="Our World", Stack=false, Quantity=1,
                        ItemType=NextGenSoftware.OASIS.API.Core.Enums.InventoryItemType.QuestItem,
                        Description="Jurassic rescue. Visit My Pets in a nature area and cast Grow to walk with Fern."
                    }, operationId:new Guid(key));
                if (saved.IsError || saved.Result == null)
                    return new() { IsError=true, Message="Could not confirm Fern in your bag. Check your inventory." };
                return new() { Result=prior };
            }
            if (observation.WarmEggs)
            {
                if (prior == null || distance > 50 || !PetNest.Habitat(place.Category))
                    return new() { IsError=true, Message="Move closer to a nature area to warm eggs." };
                var saved = await EggsManager.Instance.WarmNestsAsync(avatarId);
                if (saved.IsError || !saved.Result) return new() { IsError=true, Message="Could not warm eggs." };
                return new() { Result=prior };
            }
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
    public bool RescueStegosaurus {get;set;}
    public bool ActivityPulse {get;set;}
    public bool AdventureCheckIn {get;set;}
    public bool ConfirmPresence {get;set;}
    public bool WarmEggs {get;set;}
    public DateTime ObservedUtc {get;set;}
}

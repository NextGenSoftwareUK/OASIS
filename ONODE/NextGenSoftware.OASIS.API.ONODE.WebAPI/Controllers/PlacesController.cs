using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

[ApiController, Route("api/places"), Authorize]
public sealed class PlacesController : OASISControllerBase
{
    private readonly PlaceVisitService places;

    public PlacesController(PlaceVisitService places) => this.places = places;

    public sealed record SeatRequest(string Code,string Game=null);

    [HttpPost("ranked-seat")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<OASISResult<bool>> PairRankedSeat([FromBody] SeatRequest request)
        => new() { Result=await RankedRoundWorker.PairSeat(AvatarId,request?.Code,request?.Game) };

    [HttpGet("journal")]
    public Task<OASISResult<KarmaManager.JournalProgress>> Journal()
        => KarmaManager.Instance.JournalAsync(AvatarId);

    [HttpPost("journal")]
    public Task<OASISResult<KarmaManager.JournalProgress>> Learn([FromBody] KarmaManager.JournalCard card)
        => KarmaManager.Instance.JournalAsync(AvatarId,card);

    [HttpPost("species")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<OASISResult<LocalSpecies[]>> Species([FromBody] ForecastArea area, CancellationToken token)
    {
        if (area?.Latitude is not (>= -90 and <= 90) || area.Longitude is not (>= -180 and <= 180))
            return new OASISResult<LocalSpecies[]> { IsError = true, Message = "Invalid search area." };
        var rows=await LocalSpecies.Load(area.Latitude.Value,area.Longitude.Value,token);
        return rows==null ? new OASISResult<LocalSpecies[]> { IsError=true, Message="Species lookup unavailable." }
            : new OASISResult<LocalSpecies[]> { Result=rows };
    }

    [HttpPost("forecast")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<OASISResult<string>> Forecast([FromBody] ForecastArea area, CancellationToken token)
    {
        if (area?.Latitude is not (>= -90 and <= 90) || area.Longitude is not (>= -180 and <= 180))
            return new OASISResult<string> { IsError = true, Message = "Invalid forecast area." };
        return new OASISResult<string> { Result = await BreakForecast.Load(area.Latitude.Value, area.Longitude.Value, token) };
    }

    [HttpGet("nearby")]
    public Task<OASISResult<WorldscapePlace[]>> Nearby([FromQuery] string category, [FromQuery] double latitude, [FromQuery] double longitude, CancellationToken token)
        => places.Nearby(category, latitude, longitude, token);

    [HttpGet("presence")]
    public Task<OASISResult<List<PlaceVisitRecord>>> Presence() => places.Presence(AvatarId);

    [HttpGet("visits")]
    public Task<OASISResult<object>> Visits([FromQuery] int offset = 0, [FromQuery] int limit = 50)
        => places.Visits(AvatarId, offset, limit);

    [HttpPost("light-mission")]
    public Task<OASISResult<LightMission>> RestoreLight([FromBody] LightCommand command)
        => KarmaManager.Instance.LightAsync(AvatarId,command);

    [HttpPost("light-zones")]
    public Task<OASISResult<string[]>> LightZones([FromBody] string[] sites)
        => HolonManager.Instance.LightZonesAsync(sites);

    [HttpGet("planet-light")]
    public Task<OASISResult<PlanetLight>> ReadPlanetLight() => HolonManager.Instance.PlanetLightAsync();

    [HttpPost("journey")]
    public Task<OASISResult<NextGenSoftware.OGEngine.Shared.WorldJourney>> Journey([FromBody] JourneyCommand command)
        => JourneyManager.PlayAsync(AvatarId,command);

    [HttpPost("cross-time")]
    public Task<OASISResult<CrossTimeView>> CrossTime([FromBody] CrossTimeCommand command)
        => CrossTimeManager.PlayAsync(AvatarId,command);

    [HttpPost("observe")]
    public Task<OASISResult<PlaceVisitRecord>> Observe([FromBody] PlaceObservation observation, CancellationToken token)
        => places.Observe(AvatarId, observation, token);
}

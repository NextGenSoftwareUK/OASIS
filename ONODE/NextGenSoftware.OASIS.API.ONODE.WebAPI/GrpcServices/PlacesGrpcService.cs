using System;
using System.Text.Json;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices;

public sealed class PlacesGrpcService : PlacesService.PlacesServiceBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly PlaceVisitService places;

    public PlacesGrpcService(PlaceVisitService places) => this.places = places;

    public override Task<PlacesResult> Nearby(PlacesNearbyRequest request, ServerCallContext context)
        => Execute(context, _ => places.Nearby(request.Category, request.Latitude, request.Longitude, context.CancellationToken));

    public override Task<PlacesResult> Presence(Empty request, ServerCallContext context)
        => Execute(context, places.Presence);

    public override Task<PlacesResult> Visits(PlacesVisitsRequest request, ServerCallContext context)
        => Execute(context, avatarId => places.Visits(avatarId, request.Offset, request.HasLimit ? request.Limit : 50));

    public override Task<PlacesResult> Observe(PlacesObservationRequest request, ServerCallContext context)
        => Execute(context, avatarId => places.Observe(avatarId, new PlaceObservation
        {
            Id = Guid.TryParse(request.Id, out var id) ? id : Guid.Empty,
            PlaceId = request.PlaceId,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            ObservedUtc = ReadTimestamp(request.ObservedUtc),
            WarmEggs = request.WarmEggs,
            RescueStegosaurus = request.RescueStegosaurus,
            SourceApp = request.HasSourceApp ? request.SourceApp : "Our World"
        }, context.CancellationToken));

    public override Task<PlacesResult> IncubateEgg(IncubateEggRequest request, ServerCallContext context)
        => Execute(context, actor => NextGenSoftware.OASIS.API.Core.Managers.EggsManager.Instance.IncubateAsync(actor,Guid.TryParse(request.EggId,out var eggId) ? eggId : Guid.Empty));

    public override Task<PlacesResult> PetCare(PetCareRequest request, ServerCallContext context)
        => Execute(context, actor => NextGenSoftware.OASIS.API.Core.Managers.EggsManager.Instance.CareAsync(actor,new NextGenSoftware.OASIS.API.Core.Managers.SanctuaryCommand {
                OperationId=Guid.TryParse(request.OperationId,out var op)?op:Guid.Empty,
                Revision=request.Revision,Action=request.Action,
                PetId=Guid.TryParse(request.PetId,out var pet)?pet:Guid.Empty,Choice=request.Choice
            }));

    public override Task<PlacesResult> PetArena(PetArenaRequest request, ServerCallContext context)
        => Execute(context, actor => NextGenSoftware.OASIS.API.Core.Managers.HarmonyArenaManager.PlayAsync(actor,new NextGenSoftware.OASIS.API.Core.Managers.ArenaCommand {
                OperationId=Guid.TryParse(request.OperationId,out var op)?op:Guid.Empty,
                Revision=request.Revision,Action=request.Action,
                SessionId=Guid.TryParse(request.SessionId,out var session)?session:Guid.Empty,Team=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(request.Team,x=>Guid.TryParse(x,out var parsed)?parsed:Guid.Empty))
            }));

    public override Task<PlacesResult> CrossTime(CrossTimeRequest request, ServerCallContext context)
        => Execute(context, actor => NextGenSoftware.OASIS.API.Core.Managers.CrossTimeManager.PlayAsync(actor,new NextGenSoftware.OASIS.API.Core.Managers.CrossTimeCommand {
                SessionId=Guid.TryParse(request.SessionId,out var id)?id:Guid.Empty,
                OperationId=Guid.TryParse(request.OperationId,out var op)?op:Guid.Empty,
                Revision=request.Revision, Action=request.Action,
                VisitId=Guid.TryParse(request.VisitId,out var visit)?visit:Guid.Empty
            }));

    private static DateTime ReadTimestamp(Timestamp timestamp)
    {
        try { return timestamp?.ToDateTime() ?? default; }
        catch (InvalidOperationException) { return default; }
    }

    private static async Task<PlacesResult> Execute<T>(ServerCallContext context, Func<Guid, Task<OASISResult<T>>> operation)
    {
        Guid avatarId;
        try { avatarId = AuthenticatedRequestAvatar.RequireId(context.GetHttpContext()); }
        catch (InvalidOperationException)
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "An authenticated avatar is required."));
        }

        var result = await operation(avatarId);
        return new PlacesResult
        {
            IsError = result.IsError,
            IsWarning = result.IsWarning,
            Message = result.Message ?? string.Empty,
            Json = JsonSerializer.Serialize(result.Result, JsonOptions)
        };
    }
}

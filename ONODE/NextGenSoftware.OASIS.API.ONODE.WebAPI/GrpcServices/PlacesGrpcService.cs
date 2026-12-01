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
            SourceApp = request.HasSourceApp ? request.SourceApp : "Our World"
        }, context.CancellationToken));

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

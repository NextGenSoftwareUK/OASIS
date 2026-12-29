using Grpc.Core;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>Social and map operations that take an avatar id act only for the signed-in avatar, over REST, gRPC and GraphQL alike.</summary>
public sealed class RpcCallerOnlyTests
{
    private static (DefaultHttpContext Http, Guid Caller) SignedIn()
    {
        var caller = Guid.NewGuid();
        var http = new DefaultHttpContext();
        http.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = caller, AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
        return (http, caller);
    }

    [Fact]
    public void OnlyTheSignedInAvatarMatches()
    {
        var (http, caller) = SignedIn();

        Assert.True(AuthenticatedRequestAvatar.IsCaller(http, caller));
        Assert.False(AuthenticatedRequestAvatar.IsCaller(http, Guid.NewGuid()));
        Assert.False(AuthenticatedRequestAvatar.IsCaller(http, Guid.Empty));
        Assert.False(AuthenticatedRequestAvatar.IsCaller(new DefaultHttpContext(), caller));
        Assert.False(AuthenticatedRequestAvatar.IsCaller(null, caller));
    }

    [Fact]
    public void GraphQlRefusesAnAvatarIdThatIsNotTheCaller()
    {
        var (http, caller) = SignedIn();
        var accessor = new HttpContextAccessor { HttpContext = http };

        Assert.Equal(caller, GraphQlCaller.Require(accessor, caller));
        var refused = Assert.Throws<GraphQLException>(() => GraphQlCaller.Require(accessor, Guid.NewGuid()));
        Assert.Equal("AVATAR_NOT_CALLER", refused.Errors[0].Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EggReadsAndHatchingRequireTheSignedInOwner(bool authenticated)
    {
        var http = authenticated ? SignedIn().Http : new DefaultHttpContext();
        var accessor = new HttpContextAccessor { HttpContext = http };
        var other = Guid.NewGuid();
        var egg = Guid.NewGuid();
        var query = new GraphQL.Query();
        var mutation = new GraphQL.Mutation();
        await Assert.ThrowsAsync<GraphQLException>(() => query.GetAllEggs(other, accessor));
        await Assert.ThrowsAsync<GraphQLException>(() => query.GetCurrentEggQuests(other, accessor));
        await Assert.ThrowsAsync<GraphQLException>(() => query.GetEggQuestLeaderboard(other, accessor));
        await Assert.ThrowsAsync<GraphQLException>(() => mutation.HatchEgg(other, egg, accessor));

        var context = new MessagingCallerOnlyTests.TestCallContext("/oasis.web4.EggsService/GetAllEggs", http);
        var service = new EggsGrpcService();
        var id = other.ToString();
        var replies = new[]
        {
            await service.GetAllEggs(new GetAllEggsRequest { AvatarId = id }, context),
            await service.GetCurrentEggQuests(new GetCurrentEggQuestsRequest { AvatarId = id }, context),
            await service.GetEggQuestLeaderboard(new GetEggQuestLeaderboardRequest { AvatarId = id }, context),
            await service.HatchEgg(new HatchEggRequest { AvatarId = id, EggId = egg.ToString() }, context)
        };
        Assert.All(replies, reply =>
        {
            Assert.True(reply.IsError);
            Assert.Equal("The avatar id must be the signed-in avatar.", reply.Message);
            Assert.Empty(reply.Json);
        });
    }

    [Fact]
    public async Task GrpcMapAndSocialMethodsRefuseAnotherAvatarsId()
    {
        var (http, _) = SignedIn();
        var context = new MessagingCallerOnlyTests.TestCallContext("/oasis.web4.MapService/GetMapStats", http);
        var other = Guid.NewGuid().ToString();
        var map = new MapGrpcService();
        var social = new SocialGrpcService();

        var results = new[]
        {
            (await map.GetMapStats(new MapByAvatarRequest { AvatarId = other }, context)).IsError,
            (await map.GetVisitHistory(new MapByAvatarRequest { AvatarId = other }, context)).IsError,
            (await map.GetNearbyLocations(new GetNearbyLocationsRequest { AvatarId = other, Latitude = 1, Longitude = 1 }, context)).IsError,
            (await map.VisitLocation(new VisitLocationRequest { AvatarId = other, LocationId = Guid.NewGuid().ToString() }, context)).IsError,
            (await social.GetSocialFeed(new GetSocialFeedRequest { AvatarId = other }, context)).IsError,
            (await social.GetRegisteredSocialProviders(new GetRegisteredSocialProvidersRequest { AvatarId = other }, context)).IsError,
            (await social.RegisterSocialProvider(new RegisterSocialProviderRequest { AvatarId = other, ProviderName = "x", AccessToken = "y" }, context)).IsError,
            (await social.ShareHolon(new ShareHolonRequest { AvatarId = other, HolonId = Guid.NewGuid().ToString(), Message = "m" }, context)).IsError
        };

        Assert.All(results, Assert.True);
    }
}

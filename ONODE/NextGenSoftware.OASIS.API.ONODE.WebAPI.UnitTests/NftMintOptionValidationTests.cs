using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.NFT;
using NextGenSoftware.Utilities;

public class NftMintOptionValidationTests
{
    [Theory]
    [InlineData(false, null)]
    [InlineData(false, "")]
    [InlineData(true, null)]
    [InlineData(true, "")]
    public void OmittedMintActorIsAlwaysTheAuthenticatedCaller(bool wizard, string? supplied)
    {
        var id = Guid.NewGuid();
        Assert.Equal(id, ResolveActor(id, wizard, supplied));
    }

    [Fact]
    public void OnlyWizardCanSupplyMintActorAndMissingCallerIsNeverReplaced()
    {
        var caller = Guid.NewGuid(); var other = Guid.NewGuid();
        Assert.Equal(other, ResolveActor(caller, true, other.ToString()));
        foreach (var supplied in new[] { caller.ToString(), other.ToString() })
            Assert.IsType<UnauthorizedAccessException>(Assert.Throws<System.Reflection.TargetInvocationException>(() => ResolveActor(caller, false, supplied)).InnerException);
        Assert.IsType<UnauthorizedAccessException>(Assert.Throws<System.Reflection.TargetInvocationException>(() => ResolveActor(Guid.Empty, true, other.ToString())).InnerException);
    }

    private static Guid ResolveActor(Guid caller, bool wizard, string? supplied)
        => (Guid)typeof(NftController).GetMethod("ResolveMintActorAvatarId", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { caller, wizard, supplied })!;

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task ExplicitInvalidMintActorDoesNotSilentlyBecomeCaller(string actor)
    {
        var controller = new NftController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.Avatar = new Avatar { Id=Guid.NewGuid(),AvatarType=new EnumValue<AvatarType>(AvatarType.Wizard) };
        var result = await controller.MintNftAsync(new MintNFTTransactionRequest { OnChainProvider="SuiOASIS",OffChainProvider="LocalFileOASIS",
            NFTOffChainMetaType="OASIS",NFTStandardType="SuiObject",MintedByAvatarId=actor });
        Assert.True(result.IsError); Assert.Null(result.Result); Assert.Contains("MintedByAvatarId",result.Message);
    }

    [Theory]
    [InlineData("free", "active", false, false)]
    [InlineData("bronze", "active", false, true)]
    [InlineData("silver", "trialing", false, true)]
    [InlineData("gold", "past_due", false, false)]
    [InlineData("enterprise", "active", true, false)]
    public async Task MintRequiresAnActivePaidEntitlementForOrdinaryAvatars(string plan, string status, bool expired, bool allowed)
    {
        var id = Guid.NewGuid();
        var subscriptions = new Mock<ISubscriptionService>(MockBehavior.Strict);
        subscriptions.Setup(service => service.GetSubscriptionAsync(id.ToString("D"))).ReturnsAsync(new SubscriptionRecord
        {
            UserId = id.ToString("D"), PlanId = plan, Status = status,
            CurrentPeriodEnd = DateTime.UtcNow.AddDays(expired ? -1 : 1)
        });
        using var services = new ServiceCollection().AddSingleton<ISubscriptionService>(subscriptions.Object).BuildServiceProvider();
        var factory = ActivatorUtilities.CreateFactory(typeof(NftController), Type.EmptyTypes);
        var controller = (NftController)factory(services, Array.Empty<object>());
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        controller.Avatar = new Avatar { Id = id, AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
        var nft = await controller.MintNftAsync(new MintNFTTransactionRequest { OnChainProvider = "invalid" });
        var geo = await controller.MintAndPlaceGeoNFTAsync(new MintAndPlaceGeoSpatialNFTRequest
        {
            Lat = 1, Long = 2, GlobalSpawnQuantity = 10, PlayerSpawnQuantity = 1, OnChainProvider = "invalid"
        });
        Assert.True(nft.IsError);
        Assert.True(geo.IsError);
        Assert.Contains(allowed ? "OnChainProvider" : "active subscription", nft.Message);
        Assert.Contains(allowed ? "OnChainProvider" : "active subscription", geo.Message);
        subscriptions.Verify(service => service.GetSubscriptionAsync(id.ToString("D")), Times.Exactly(2));
    }

    [Fact]
    public async Task MissingMintBodyReturnsExplicitError()
    {
        var controller = new NftController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.Avatar = new Avatar { Id=Guid.NewGuid(),AvatarType=new EnumValue<AvatarType>(AvatarType.Wizard) };
        var result = await controller.MintNftAsync(null!);
        Assert.True(result.IsError); Assert.Null(result.Result); Assert.Contains("body",result.Message);
    }

    [Theory]
    [InlineData(90.000001, 15.5)]
    [InlineData(-90.000001, -15.5)]
    [InlineData(30.5, 180.000001)]
    [InlineData(-30.5, -180.000001)]
    [InlineData(double.NaN, 15.5)]
    [InlineData(30.5, double.PositiveInfinity)]
    public async Task InvalidGeoCoordinatesAreRejectedBeforeMinting(double latitude, double longitude)
    {
        var controller = new NftController();
        var result = await controller.MintAndPlaceGeoNFTAsync(new MintAndPlaceGeoSpatialNFTRequest
        {
            Lat = latitude,
            Long = longitude,
            GlobalSpawnQuantity = 10,
            PlayerSpawnQuantity = 1
        });

        Assert.True(result.IsError);
        Assert.Null(result.Result);
        Assert.Contains("GPS coordinates", result.Message);
    }
    [Theory]
    [InlineData("OnChainProvider")]
    [InlineData("OffChainProvider")]
    [InlineData("NFTOffChainMetaType")]
    [InlineData("NFTStandardType")]
    public async Task UndefinedNumericOptionIsRejectedBeforeMintManagerAccess(string field)
    {
        var controller = new NftController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.Avatar = new Avatar { Id=Guid.NewGuid(),AvatarType=new EnumValue<AvatarType>(AvatarType.Wizard) };
        var request = new MintNFTTransactionRequest { OnChainProvider="SuiOASIS",OffChainProvider="LocalFileOASIS",
            NFTOffChainMetaType="OASIS",NFTStandardType="SuiObject" };
        typeof(MintNFTTransactionRequest).GetProperty(field)!.SetValue(request,"2147483647");
        var result = await controller.MintNftAsync(request);
        Assert.True(result.IsError); Assert.Null(result.Result); Assert.Contains(field,result.Message);
    }
}

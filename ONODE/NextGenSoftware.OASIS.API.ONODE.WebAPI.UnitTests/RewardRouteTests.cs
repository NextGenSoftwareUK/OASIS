using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Avatar;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>The real reward routes: one Idempotency-Key is one reward, and a failed save can be retried.</summary>
[Collection("COSMIC hosted global state")]
public sealed class RewardRouteTests
{
    private static async Task WithDetail(AvatarDetail detail, Func<bool> saveFails, Func<AvatarProfileController, Task> call)
    {
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatarDetail(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => new OASISResult<IAvatarDetail>(detail) { IsLoaded = true });
        provider.Setup(p => p.LoadAvatarDetailAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatarDetail>(detail) { IsLoaded = true });
        OASISResult<IAvatarDetail> Save(IAvatarDetail value) => saveFails()
            ? new OASISResult<IAvatarDetail> { IsError = true, Message = "The store is down." }
            : new OASISResult<IAvatarDetail>(value) { IsSaved = true };
        provider.Setup(p => p.SaveAvatarDetail(It.IsAny<IAvatarDetail>())).Returns((IAvatarDetail value) => Save(value));
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail value) => Save(value));

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);

        var field = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        field.SetValue(null, Activator.CreateInstance(typeof(AvatarManager),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { provider.Object, dna, routing }, null));
        try
        {
            var context = new DefaultHttpContext();
            context.Items["Avatar"] = new CoreAvatar { Id = detail.Id, AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
            context.Request.Headers["Idempotency-Key"] = Guid.NewGuid().ToString("D");
            await call(new AvatarProfileController(null!, null!, null!) { ControllerContext = new ControllerContext { HttpContext = context } });
        }
        finally { field.SetValue(null, previous); }
    }

    private static AvatarDetail NewDetail() => new() { Id = Guid.NewGuid(), XP = 10, Inventory = new List<IInventoryItem>(), MetaData = new() };

    [Fact]
    public async Task AddXpTwiceWithOneKeyAddsOnce()
    {
        var detail = NewDetail();
        await WithDetail(detail, () => false, async controller =>
        {
            await controller.AddXp(new AddXpRequest { Amount = 5 });
            var again = await controller.AddXp(new AddXpRequest { Amount = 5 });
            Assert.False(again.Result.IsError, again.Result.Message);
        });
        Assert.Equal(15, detail.XP);
    }

    [Fact]
    public async Task AFailedXpSaveAnswers503()
    {
        await WithDetail(NewDetail(), () => true, async controller =>
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await controller.AddXp(new AddXpRequest { Amount = 5 })).StatusCode));
    }

    [Fact]
    public async Task AddItemTwiceWithOneKeyAddsOnce()
    {
        var detail = NewDetail();
        InventoryItem Ammo() => new() { Name = "Ammo", GameSource = "ODOOM", Quantity = 3, Stack = true };
        await WithDetail(detail, () => false, async controller =>
        {
            await controller.AddItemToAvatarInventory(Ammo());
            var again = await controller.AddItemToAvatarInventory(Ammo());
            Assert.False(again.Result.IsError, again.Result.Message);
        });
        Assert.Equal(3, Assert.Single(detail.Inventory).Quantity);
    }
}

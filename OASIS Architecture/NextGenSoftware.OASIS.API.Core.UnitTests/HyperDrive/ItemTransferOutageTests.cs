using NextGenSoftware.OASIS.API.Core.Objects;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    [Fact]
    public async Task LegacyItemTransferKeepsTheSendersItemWhenTheReceiverCannotBeLoaded()
    {
        var provider = CreateActiveProvider();
        var dna = CreateDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var sender = new AvatarDetail { Id = Guid.NewGuid() };
        sender.Inventory = new List<IInventoryItem> { new InventoryItem { Id = Guid.NewGuid(), Name = "key", Quantity = 1 } };
        var receiver = Guid.NewGuid();
        provider.Setup(value => value.LoadAvatarDetailAsync(sender.Id, 0)).ReturnsAsync(new OASISResult<IAvatarDetail>(sender));
        provider.Setup(value => value.LoadAvatarDetailAsync(receiver, 0)).ReturnsAsync(new OASISResult<IAvatarDetail>
            { IsError = true, Message = "provider unavailable" });
        provider.Setup(value => value.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync(new OASISResult<IAvatarDetail>(sender));
        var manager = new AvatarManager(provider.Object, dna, providers);

        var sent = await manager.SendItemToAvatarAsync(sender.Id, receiver.ToString(), "key");

        Assert.True(sent.IsError);
        Assert.Contains("Error loading target avatar", sent.Message);
        Assert.Single(sender.Inventory);
        Assert.DoesNotContain(provider.Invocations, call => call.Method.Name is "SaveAvatarDetail" or "SaveAvatarDetailAsync");
    }

    [Fact]
    public async Task LegacyItemTransferReturnsTheItemToTheSenderWhenTheReceiverCannotBeSaved()
    {
        var provider = CreateActiveProvider();
        var dna = CreateDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var sender = new AvatarDetail { Id = Guid.NewGuid() };
        sender.Inventory = new List<IInventoryItem> { new InventoryItem { Id = Guid.NewGuid(), Name = "key", Quantity = 1 } };
        var receiver = new AvatarDetail { Id = Guid.NewGuid() };
        provider.Setup(value => value.LoadAvatarDetailAsync(sender.Id, 0)).ReturnsAsync(new OASISResult<IAvatarDetail>(sender));
        provider.Setup(value => value.LoadAvatarDetailAsync(receiver.Id, 0)).ReturnsAsync(new OASISResult<IAvatarDetail>(receiver));
        provider.Setup(value => value.SaveAvatarDetailAsync(It.Is<IAvatarDetail>(detail => detail.Id == sender.Id)))
            .ReturnsAsync(new OASISResult<IAvatarDetail>(sender));
        provider.Setup(value => value.SaveAvatarDetailAsync(It.Is<IAvatarDetail>(detail => detail.Id == receiver.Id)))
            .ReturnsAsync(new OASISResult<IAvatarDetail> { IsError = true, Message = "provider unavailable" });
        var manager = new AvatarManager(provider.Object, dna, providers);

        var sent = await manager.SendItemToAvatarAsync(sender.Id, receiver.Id.ToString(), "key");

        Assert.True(sent.IsError);
        Assert.Contains("returned to the sender", sent.Message);
        Assert.Single(sender.Inventory);
    }
}

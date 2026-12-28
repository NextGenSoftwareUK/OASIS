using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public partial class HyperDriveProviderExecutionTests
{
    [Fact]
    public async Task ABalancedReadGoesToTheStoreTheNodeIsOn()
    {
        foreach (var currentIsSecond in new[] { false, true })
            await ReadSixTimes(currentIsSecond);
    }

    private async Task ReadSixTimes(bool currentIsSecond)
    {
        var id = Guid.NewGuid();
        var dna = CreateDna(HyperDriveModes.V2);
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        dna.OASIS.StorageProviders.AutoFailOverProviders = "MongoDBOASIS,SQLLiteDBOASIS";
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = true };
        var first = CreateActiveProvider(ProviderType.MongoDBOASIS, "first");
        var second = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "second");
        foreach (var provider in new[] { first, second })
        {
            provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            provider.Setup(x => x.LoadAvatar(id, 0)).Returns(new OASISResult<IAvatar>(new Avatar { Id = id }));
            provider.Setup(x => x.LoadAvatarAsync(id, 0)).ReturnsAsync(new OASISResult<IAvatar>(new Avatar { Id = id }));
            providers.RegisterProvider(provider.Object).Should().BeTrue();
        }
        var both = new[] { new EnumValue<ProviderType>(ProviderType.MongoDBOASIS), new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS) };
        providers.SetAndReplaceAutoFailOverListForProviders(both).IsError.Should().BeFalse();
        providers.SetAndReplaceAutoLoadBalanceListForProviders(both).IsError.Should().BeFalse();
        providers.SetAndActivateCurrentStorageProvider(currentIsSecond ? second.Object : first.Object).IsError.Should().BeFalse();
        var drive = new OASISHyperDrive(providers);

        for (var read = 0; read < 6; read++)
        {
            var request = new StorageOperationRequest { Operation = "LoadAvatar", AvatarId = id };
            (await drive.RouteRequestAsync<IAvatar>(request)).IsError.Should().BeFalse();
            drive.RouteRequest<IAvatar>(request).IsError.Should().BeFalse();
        }

        var unused = currentIsSecond ? first : second;
        unused.Invocations.Count(call => call.Method.Name.StartsWith("LoadAvatar")).Should().Be(0);
    }
}

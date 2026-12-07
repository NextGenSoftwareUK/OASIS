using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    [Theory]
    [InlineData(null, 0)]
    [InlineData(OASISResultErrorCodes.RecordNotFound, 1)]
    public async Task LegacyKarmaCreatesAnAvatarDetailOnlyWhenTheProviderSaysItIsMissing(string? errorCode, int saves)
    {
        var provider = CreateActiveProvider();
        var dna = CreateDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var id = Guid.NewGuid();
        provider.Setup(value => value.LoadAvatarDetailAsync(id, 0)).ReturnsAsync(new OASISResult<IAvatarDetail>
            { IsError = true, ErrorCode = errorCode!, Message = errorCode ?? "provider unavailable" });
        var manager = new AvatarManager(provider.Object, dna, providers);

        await manager.AddKarmaToAvatarAsync(id, KarmaTypePositive.Other, KarmaSourceType.Other, "owned", "outage");

        Assert.Equal(saves, provider.Invocations.Count(call => call.Method.Name is "SaveAvatarDetail" or "SaveAvatarDetailAsync"));
    }
}

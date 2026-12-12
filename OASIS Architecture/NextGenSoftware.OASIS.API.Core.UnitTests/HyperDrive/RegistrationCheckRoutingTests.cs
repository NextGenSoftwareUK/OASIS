using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void AvailabilityChecksLeaveTheNodeWideFailoverSettingAlone(bool username)
    {
        var provider = CreateActiveProvider();
        var dna = CreateDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var manager = new AvatarManager(provider.Object, dna, providers);
        var before = OASISRequestContext.RequestRoutingOverrides;
        // This one request has failover off.
        OASISRequestContext.RequestRoutingOverrides = new ProviderRoutingOverrides(autoFailoverEnabled: false);
        try
        {
            if (username) manager.CheckIfUsernameIsAlreadyInUse("someone");
            else manager.CheckIfEmailIsAlreadyInUse("someone@example.invalid", sendMail: false);
        }
        finally { OASISRequestContext.RequestRoutingOverrides = before; }

        Assert.True(providers.IsAutoFailOverEnabled);
    }
}

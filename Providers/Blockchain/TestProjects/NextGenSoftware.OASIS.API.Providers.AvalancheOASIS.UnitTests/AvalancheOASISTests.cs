using System;
using System.Threading.Tasks;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.AvalancheOASIS;

namespace NextGenSoftware.OASIS.API.Providers.AvalancheOASIS.UnitTests;

/// <summary>Offline contract of AvalancheOASIS: nothing here needs a chain; no request can leave the machine.</summary>
public class AvalancheOASISTests
{
    private static AvalancheOASIS Provider() => new AvalancheOASIS("http://127.0.0.1:1",
        "0000000000000000000000000000000000000000000000000000000000000001",
        "0x0000000000000000000000000000000000000001");

    [Fact]
    public void IdentifiesItselfAsAStorageAndNetworkProvider()
    {
        var provider = Provider();
        Assert.Equal("AvalancheOASIS", provider.ProviderName);
        Assert.True(!string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.Equal(ProviderType.AvalancheOASIS, provider.ProviderType.Value);
        Assert.Equal(ProviderCategory.StorageAndNetwork, provider.ProviderCategory.Value);
        Assert.False(provider.IsProviderActivated);
    }

    [Fact]
    public async Task ActivationWithoutAReachableNodeReportsTheErrorAndStaysInactive()
    {
        var provider = Provider();
        var result = await provider.ActivateProviderAsync();
        Assert.True(result.IsError);
        Assert.False(provider.IsProviderActivated);
    }
}

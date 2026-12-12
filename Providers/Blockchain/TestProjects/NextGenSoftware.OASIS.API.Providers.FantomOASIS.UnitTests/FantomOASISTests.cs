using System;
using System.Threading.Tasks;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.FantomOASIS;

namespace NextGenSoftware.OASIS.API.Providers.FantomOASIS.UnitTests;

/// <summary>Offline contract of FantomOASIS: nothing here needs a chain; no request can leave the machine.</summary>
public class FantomOASISTests
{
    private static FantomOASIS Provider() => new FantomOASIS("http://127.0.0.1:1",
        "0000000000000000000000000000000000000000000000000000000000000001",
        "0x0000000000000000000000000000000000000001");

    [Fact]
    public void IdentifiesItselfAsAStorageAndNetworkProvider()
    {
        var provider = Provider();
        Assert.Equal("FantomOASIS", provider.ProviderName);
        Assert.True(!string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.Equal(ProviderType.FantomOASIS, provider.ProviderType.Value);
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

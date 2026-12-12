using System;
using System.Threading.Tasks;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.BaseOASIS;

namespace NextGenSoftware.OASIS.API.Providers.BaseOASIS.UnitTests;

/// <summary>Offline contract of BaseOASIS: nothing here needs a chain; no request can leave the machine.</summary>
public class BaseOASISTests
{
    private static BaseOASIS Provider() => new BaseOASIS("http://127.0.0.1:1",
        "0000000000000000000000000000000000000000000000000000000000000001",
        contractAddress: "0x0000000000000000000000000000000000000001");

    [Fact]
    public void IdentifiesItselfAsAStorageAndNetworkProvider()
    {
        var provider = Provider();
        Assert.Equal("BaseOASIS", provider.ProviderName);
        Assert.True(!string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.Equal(ProviderType.BaseOASIS, provider.ProviderType.Value);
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

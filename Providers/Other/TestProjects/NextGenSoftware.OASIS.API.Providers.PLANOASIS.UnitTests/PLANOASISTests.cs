using NextGenSoftware.OASIS.API.Core.Enums;
using Xunit;
using Provider = global::NextGenSoftware.OASIS.API.Providers.BlockStackOASIS.PLANOASIS;

namespace NextGenSoftware.OASIS.API.Providers.PLANOASIS.UnitTests;

/// <summary>Offline contract of PLANOASIS: nothing here can leave the machine.</summary>
public class PLANOASISProviderTests
{
    [Fact]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("https://plan.invalid/v1", "key");
        Assert.Equal("PLANOASIS", provider.ProviderName);
        Assert.Equal(ProviderType.PLANOASIS, provider.ProviderType.Value);
        Assert.False(provider.IsProviderActivated);
    }
}

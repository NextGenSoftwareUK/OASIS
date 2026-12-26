using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// Describing an NFT provider reads the provider registry as it is: a registered provider is returned without being
/// activated, a provider that is not registered is not found, and a registered provider that cannot mint NFTs is refused.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class NFTProviderLookupTests
{
    private static Mock<IOASISStorageProvider> Provider(ProviderType type, bool nft)
    {
        var provider = new Mock<IOASISStorageProvider>();
        if (nft)
            provider.As<IOASISNFTProvider>();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(type));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns(type + " test provider");
        provider.SetupGet(p => p.IsProviderActivated).Returns(false);
        provider.Setup(p => p.DeActivateProvider()).Returns(new OASISResult<bool>(true));
        provider.Setup(p => p.DeActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        return provider;
    }

    [Fact]
    public void A_registered_nft_provider_is_described_without_being_activated()
    {
        using var world = new NFTTestWorld();
        var provider = Provider(ProviderType.ArbitrumOASIS, nft: true);
        Assert.True(ProviderManager.Instance.RegisterProvider(provider.Object), "Another test left an ArbitrumOASIS provider registered.");
        try
        {
            var found = world.NFTs(Guid.NewGuid()).FindNFTProvider(ProviderType.ArbitrumOASIS);

            Assert.False(found.IsError, found.Message);
            Assert.Same(provider.Object, found.Result);
            Assert.False(found.Result.IsProviderActivated);
            provider.Verify(p => p.ActivateProvider(), Times.Never);
            provider.Verify(p => p.ActivateProviderAsync(), Times.Never);
        }
        finally
        {
            ProviderManager.Instance.UnRegisterProvider(provider.Object);
        }
    }

    [Fact]
    public void A_provider_that_is_not_registered_is_not_found()
    {
        using var world = new NFTTestWorld();

        var found = world.NFTs(Guid.NewGuid()).FindNFTProvider(ProviderType.AvalancheOASIS);

        Assert.True(found.IsError);
        Assert.Equal(OASISResultErrorCodes.RecordNotFound, found.ErrorCode);
        Assert.Null(found.Result);
    }

    [Fact]
    public void A_registered_provider_that_cannot_mint_nfts_is_refused_and_not_activated()
    {
        using var world = new NFTTestWorld();
        var provider = Provider(ProviderType.BaseOASIS, nft: false);
        Assert.True(ProviderManager.Instance.RegisterProvider(provider.Object), "Another test left a BaseOASIS provider registered.");
        try
        {
            var found = world.NFTs(Guid.NewGuid()).FindNFTProvider(ProviderType.BaseOASIS);

            Assert.True(found.IsError);
            Assert.Null(found.Result);
            provider.Verify(p => p.ActivateProvider(), Times.Never);
            provider.Verify(p => p.ActivateProviderAsync(), Times.Never);
        }
        finally
        {
            ProviderManager.Instance.UnRegisterProvider(provider.Object);
        }
    }
}

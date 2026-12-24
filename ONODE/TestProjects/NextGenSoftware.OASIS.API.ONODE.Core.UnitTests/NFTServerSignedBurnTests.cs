using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>A burn the node signs needs a Wizard, and is refused before anything is burnt or deleted.</summary>
[Collection("ProviderManagerSingleton")]
public sealed class NFTServerSignedBurnTests
{
    [Fact]
    public async Task TheCreatorCanDeleteTheirRecordWithoutABurn()
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var nft = world.Seed(owner, HolonType.Web3NFT);

        var result = await world.NFTs(owner).DeleteWeb3NFTAsync(owner, nft.Id, softDelete: false, burnWeb3NFT: false);

        result.IsError.Should().BeFalse(result.Message);
        world.Contains(nft.Id).Should().BeFalse();
    }

    [Fact]
    public async Task ABurnTheServerSignsNeedsAWizardEvenForTheCreator()
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var nft = world.Seed(owner, HolonType.Web3NFT);

        var result = await world.NFTs(owner).DeleteWeb3NFTAsync(owner, nft.Id, softDelete: false, burnWeb3NFT: true);

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain(NFTManager.BurnRequiresWizardMessage);
        world.Contains(nft.Id).Should().BeTrue();
    }

    [Fact]
    public async Task AWizardPassesTheOwnerCheckWithABurn()
    {
        using var world = new NFTTestWorld();
        var wizard = world.NewWizard();
        var nft = world.Seed(Guid.NewGuid(), HolonType.Web3NFT);

        var result = await world.NFTs(wizard).DeleteWeb3NFTAsync(wizard, nft.Id, softDelete: false, burnWeb3NFT: true);

        result.Message.Should().NotContain(NFTManager.BurnRequiresWizardMessage);
        world.Contains(nft.Id).Should().BeFalse();
    }

    [Theory]
    [InlineData(HolonType.Web4NFT)]
    [InlineData(HolonType.Web4GeoNFT)]
    public async Task TheCreatorsBurnOfAWeb4NftIsRefusedBeforeAnyChildIsTouched(HolonType type)
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var parent = world.Seed(owner, type);
        var child = world.Seed(owner, HolonType.Web3NFT, parent.Id);

        var result = type == HolonType.Web4NFT
            ? await world.NFTs(owner).DeleteWeb4NFTAsync(owner, parent.Id, false, true, true)
            : await world.NFTs(owner).DeleteWeb4GeoNFTAsync(owner, parent.Id, false, true, true);

        result.IsError.Should().BeTrue();
        world.Contains(parent.Id).Should().BeTrue();
        world.Contains(child.Id).Should().BeTrue();
    }

    [Fact]
    public async Task ABurnWithoutTheOwnersKeyNeedsAWizard()
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var nft = world.Seed(owner, HolonType.Web3NFT);

        var result = await world.NFTs(owner).BurnWeb3NFTAsync(new BurnWeb3NFTRequest
        {
            Web3NFTId = nft.Id, BurntByAvatarId = owner, OwnerPrivateKey = "", OwnerPublicKey = "", OwnerSeedPhrase = ""
        });

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain(NFTManager.BurnRequiresWizardMessage);
    }
}

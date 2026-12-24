using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>Delete, burn and remint check who owns the stored record before anything is burnt, minted or deleted.</summary>
[Collection("ProviderManagerSingleton")]
public sealed class NFTOwnerChecksTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherAvatarCannotDeleteAWeb3Nft(bool burn)
    {
        using var world = new NFTTestWorld();
        var nft = world.Seed(Guid.NewGuid(), HolonType.Web3NFT);

        var result = await world.NFTs(Guid.NewGuid()).DeleteWeb3NFTAsync(Guid.NewGuid(), nft.Id, softDelete: false, burnWeb3NFT: burn);

        result.IsError.Should().BeTrue();
        world.Contains(nft.Id).Should().BeTrue();
        world.Deletes.Should().Be(0);
    }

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
    [InlineData(HolonType.Web4NFT, false)]
    [InlineData(HolonType.Web4NFT, true)]
    [InlineData(HolonType.Web4GeoNFT, false)]
    [InlineData(HolonType.Web4GeoNFT, true)]
    public async Task AnotherAvatarCannotDeleteAWeb4NftOrItsChildren(HolonType type, bool burn)
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var parent = world.Seed(owner, type);
        var child = world.Seed(owner, HolonType.Web3NFT, parent.Id);
        var other = Guid.NewGuid();

        var result = type == HolonType.Web4NFT
            ? await world.NFTs(other).DeleteWeb4NFTAsync(other, parent.Id, false, true, burn)
            : await world.NFTs(other).DeleteWeb4GeoNFTAsync(other, parent.Id, false, true, burn);

        result.IsError.Should().BeTrue();
        world.Contains(parent.Id).Should().BeTrue();
        world.Contains(child.Id).Should().BeTrue();
        world.Deletes.Should().Be(0);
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

        // A wizard id in the request does not speak for the caller.
        var namingAWizard = await world.NFTs(owner).BurnWeb3NFTAsync(new BurnWeb3NFTRequest
        {
            Web3NFTId = nft.Id, BurntByAvatarId = world.NewWizard(), OwnerPrivateKey = "", OwnerPublicKey = "", OwnerSeedPhrase = ""
        });
        namingAWizard.Message.Should().Contain(NFTManager.BurnRequiresWizardMessage);
    }

    [Theory]
    [InlineData(HolonType.Web4NFT)]
    [InlineData(HolonType.Web4GeoNFT)]
    public async Task AnotherAvatarCannotRemint(HolonType type)
    {
        using var world = new NFTTestWorld();
        var parent = world.Seed(Guid.NewGuid(), type);
        var before = world.Snapshot(parent.Id);
        var caller = Guid.NewGuid();
        world.SignInWithPlan(caller);
        var manager = world.NFTs(caller);

        string message;
        bool isError;
        if (type == HolonType.Web4NFT)
        {
            var result = await manager.RemintNftAsync(new RemintWeb4NFTRequest { Web4NFT = new API.Core.Objects.NFT.Web4NFT { Id = parent.Id, MintedByAvatarId = parent.CreatedByAvatarId } });
            (isError, message) = (result.IsError, result.Message);
        }
        else
        {
            var result = await manager.RemintGeoNftAsync(new RemintWeb4GeoNFTRequest { Web4GeoNFT = new API.Core.Objects.NFT.Web4OASISGeoSpatialNFT { Id = parent.Id, MintedByAvatarId = parent.CreatedByAvatarId } });
            (isError, message) = (result.IsError, result.Message);
        }

        isError.Should().BeTrue();
        message.Should().NotBeNullOrWhiteSpace().And.NotContain(NextGenSoftware.OASIS.API.Core.Services.Subscriptions.NftMintPlanRule.PlanRequiredMessage);
        world.Snapshot(parent.Id).Should().Be(before);
        world.Writes.Should().Be(0);
    }
}

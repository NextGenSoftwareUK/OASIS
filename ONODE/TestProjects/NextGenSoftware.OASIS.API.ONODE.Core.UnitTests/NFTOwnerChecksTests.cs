using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.Common;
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

        result.Message.Should().NotContain(NFTManager.BurnRequiresWizardMessage).And.NotContain(NFTManager.NotYourNFTMessage);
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

    [Theory]
    [InlineData(HolonType.Web4NFTCollection)]
    [InlineData(HolonType.Web4GeoNFTCollection)]
    public async Task ARefusedBurnLeavesTheWholeCollectionAsItWas(HolonType type)
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var (collection, nft, token) = SeedCollection(world, owner, type);
        var before = new[] { collection, nft, token }.Select(world.Snapshot).ToList();

        var result = await DeleteCollection(world, owner, type, collection, burn: true);

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain(NFTManager.BurnRequiresWizardMessage);
        new[] { collection, nft, token }.Select(world.Snapshot).Should().Equal(before);
        world.Writes.Should().Be(0);
        world.Deletes.Should().Be(0);
    }

    [Theory]
    [InlineData(HolonType.Web4NFTCollection)]
    [InlineData(HolonType.Web4GeoNFTCollection)]
    public async Task AnotherAvatarCannotDeleteACollection(HolonType type)
    {
        using var world = new NFTTestWorld();
        var (collection, nft, token) = SeedCollection(world, Guid.NewGuid(), type);

        var result = await DeleteCollection(world, Guid.NewGuid(), type, collection, burn: false);

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain(NFTManager.NotYourNFTMessage);
        new[] { collection, nft, token }.Should().OnlyContain(id => world.Contains(id));
        world.Writes.Should().Be(0);
        world.Deletes.Should().Be(0);
    }

    [Theory]
    [InlineData(HolonType.Web4NFTCollection)]
    [InlineData(HolonType.Web4GeoNFTCollection)]
    public async Task AWizardsBurnIsNotRefusedForACollection(HolonType type)
    {
        using var world = new NFTTestWorld();
        var wizard = world.NewWizard();
        var (collection, _, _) = SeedCollection(world, Guid.NewGuid(), type);

        var result = await DeleteCollection(world, wizard, type, collection, burn: true);

        result.Message.Should().NotContain(NFTManager.BurnRequiresWizardMessage).And.NotContain(NFTManager.NotYourNFTMessage);
        world.Deletes.Should().BePositive();
    }

    private static (Guid Collection, Guid Nft, Guid Token) SeedCollection(NFTTestWorld world, Guid owner, HolonType type)
    {
        bool geo = type == HolonType.Web4GeoNFTCollection;
        var nft = world.Seed(owner, geo ? HolonType.Web4GeoNFT : HolonType.Web4NFT);
        var token = world.Seed(owner, HolonType.Web3NFT, nft.Id);
        Holon collection = geo
            ? new API.Core.Holons.Web4GeoNFTCollection { Web4GeoNFTIds = new List<string> { nft.Id.ToString() } }
            : new API.Core.Holons.Web4NFTCollection { Web4NFTIds = new List<string> { nft.Id.ToString() } };
        collection.HolonType = type;
        collection.CreatedByAvatarId = owner;
        world.Put(collection);
        return (collection.Id, nft.Id, token.Id);
    }

    private static Task<OASISResult<bool>> DeleteCollection(NFTTestWorld world, Guid caller, HolonType type, Guid id, bool burn) =>
        type == HolonType.Web4GeoNFTCollection
            ? world.NFTs(caller).DeleteWeb4GeoNFTCollectionAsync(caller, id, false, true, true, burn)
            : world.NFTs(caller).DeleteWeb4NFTCollectionAsync(caller, id, false, true, true, burn);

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
        message.Should().Contain(NFTManager.NotYourNFTMessage);
        world.Snapshot(parent.Id).Should().Be(before);
        world.Writes.Should().Be(0);
    }
}

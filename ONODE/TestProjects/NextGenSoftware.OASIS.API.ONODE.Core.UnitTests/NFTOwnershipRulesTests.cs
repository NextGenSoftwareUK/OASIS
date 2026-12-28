using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// Imports, collects and on-chain collection changes act for the caller. An import is a new record with a server id and
/// the importer as its only owner, so it can never overwrite a stored record or be filed under another avatar. A collect
/// adds to the caller's own inventory, for a bounded positive quantity. Only the avatar OASIS records as a collection's
/// minter (or a Wizard) can change the collection, and a new collection record is created by the caller.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class NFTOwnershipRulesTests
{
    private static Web4NFT Document(Guid id, Guid claimedOwner) => new()
    {
        Id = id,
        Title = "imported",
        Description = "imported",
        MintedByAvatarId = claimedOwner,
        CurrentOwnerAvatarId = claimedOwner,
        SendToAvatarAfterMintingId = claimedOwner,
        OnChainProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
        OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
        NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.ERC721),
        NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.OASIS),
        Web3NFTs = new List<Web3NFT> { new() { Id = Guid.NewGuid(), MintedByAvatarId = claimedOwner, NFTTokenAddress = "0xabc" } }
    };

    private static Web4OASISGeoSpatialNFT GeoDocument(Guid id, Guid claimedOwner) => new()
    {
        Id = id,
        Title = "imported geo",
        MintedByAvatarId = claimedOwner,
        CurrentOwnerAvatarId = claimedOwner,
        PlacedByAvatarId = claimedOwner,
        GeoNFTMetaDataProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
        OnChainProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
        OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
        NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.ERC721),
        NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.OASIS),
        Web3NFTs = new List<Web3NFT>()
    };

    private static IHolon OnlyNewRecord(NFTTestWorld world, Guid except) =>
        Assert.Single(world.All().Where(h => h.Id != except && h.HolonType is HolonType.Web4NFT or HolonType.Web4GeoNFT));

    [Fact]
    public async Task AnImportNamingAStoredRecordsIdCreatesANewRecordAndLeavesTheStoredOneUnchanged()
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var importer = Guid.NewGuid();
        var stored = world.Seed(owner, HolonType.Web4NFT, owner);
        string before = world.Snapshot(stored.Id);
        world.SignIn(importer);

        var result = await world.NFTs(importer).ImportWeb4NFTAsync(importer, Document(stored.Id, owner));

        Assert.False(result.IsError, $"{result.Message} {result.Exception}");
        Assert.Equal(before, world.Snapshot(stored.Id));
        var created = OnlyNewRecord(world, stored.Id);
        Assert.NotEqual(stored.Id, created.Id);
        Assert.Equal(importer, created.CreatedByAvatarId);
        Assert.Equal(importer, created.ParentHolonId);
        Assert.Equal(created.Id, result.Result.Id);
        Assert.Equal(importer, result.Result.MintedByAvatarId);
        Assert.Equal(importer, result.Result.CurrentOwnerAvatarId);
        Assert.Equal(importer, result.Result.ImportedByAvatarId);
        Assert.Equal(Guid.Empty, result.Result.SendToAvatarAfterMintingId);
        var web3 = Assert.Single(result.Result.Web3NFTs);
        Assert.Equal(created.Id, web3.ParentWeb4NFTId);
        Assert.Equal(importer, web3.MintedByAvatarId);
    }

    [Fact]
    public async Task AnImportForAnotherAvatarIsRefusedAndSavesNothing()
    {
        using var world = new NFTTestWorld();
        var importer = Guid.NewGuid();
        var other = Guid.NewGuid();
        world.SignIn(importer);

        var result = await world.NFTs(importer).ImportWeb4NFTAsync(other, Document(Guid.NewGuid(), other));

        Assert.True(result.IsError);
        Assert.Equal(NFTManager.ImportForbiddenErrorCode, result.ErrorCode);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task AGeoImportIsPlacedAndOwnedByTheImporter()
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var importer = Guid.NewGuid();
        var stored = world.Seed(owner, HolonType.Web4GeoNFT, owner);
        string before = world.Snapshot(stored.Id);
        world.SignIn(importer);

        var result = await world.NFTs(importer).ImportWeb4GeoNFTAsync(importer, GeoDocument(stored.Id, owner));

        Assert.False(result.IsError, $"{result.Message} {result.Exception}");
        Assert.Equal(before, world.Snapshot(stored.Id));
        var created = OnlyNewRecord(world, stored.Id);
        Assert.Equal(importer, created.CreatedByAvatarId);
        Assert.Equal(importer, created.ParentHolonId);
        Assert.Equal(importer, result.Result.PlacedByAvatarId);
        Assert.Equal(importer, result.Result.MintedByAvatarId);
    }

    [Fact]
    public async Task AWeb3ImportForAnotherAvatarIsRefused()
    {
        using var world = new NFTTestWorld();
        var importer = Guid.NewGuid();
        var other = Guid.NewGuid();
        world.SignIn(importer);
        var request = new ImportWeb3NFTRequest
        {
            ImportedByAvatarId = other, Title = "web3", NFTTokenAddress = "0xdef", IsForSale = false,
            OnChainProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
            OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
            NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.ERC721)
        };

        var result = await world.NFTs(importer).ImportWeb3NFTAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(NFTManager.ImportForbiddenErrorCode, result.ErrorCode);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task AWeb3ImportIsOwnedByTheImporterAndLoadsBack()
    {
        using var world = new NFTTestWorld();
        var importer = Guid.NewGuid();
        world.SignIn(importer);
        var request = new ImportWeb3NFTRequest
        {
            Title = "web3", NFTTokenAddress = "0xdef", IsForSale = false,
            OnChainProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
            OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
            NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.ERC721)
        };

        var result = await world.NFTs(importer).ImportWeb3NFTAsync(request);

        Assert.False(result.IsError, $"{result.Message} {result.Exception}");
        var created = world.Load(result.Result.Id);
        Assert.Equal(importer, created.CreatedByAvatarId);
        var loaded = await world.NFTs(importer).LoadWeb4NftAsync(result.Result.Id);
        Assert.False(loaded.IsError, loaded.Message);
        Assert.Equal(importer, loaded.Result.CurrentOwnerAvatarId);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task AGeoCollectIntoAnotherAvatarsInventoryIsRefused(int quantity, bool sameQuantityRule)
    {
        using var world = new NFTTestWorld();
        var caller = Guid.NewGuid();
        var other = Guid.NewGuid();
        world.SignIn(caller);

        var result = await world.NFTs(caller).CollectGeoNFTAsync(new CollectGeoNFTRequest
        {
            CollectedByAvatarId = other, GeoNFTId = Guid.NewGuid(), Quantity = quantity
        });

        Assert.True(result.IsError);
        Assert.Equal(sameQuantityRule ? NFTManager.CollectForbiddenErrorCode : NFTManager.CollectQuantityOutOfRangeErrorCode, result.ErrorCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(NFTManager.MaximumCollectQuantity + 1)]
    [InlineData(int.MaxValue)]
    public async Task AGeoCollectOutsideTheQuantityRangeIsRefused(int quantity)
    {
        using var world = new NFTTestWorld();
        var caller = Guid.NewGuid();
        world.SignIn(caller);

        var result = await world.NFTs(caller).CollectGeoNFTAsync(new CollectGeoNFTRequest { GeoNFTId = Guid.NewGuid(), Quantity = quantity });

        Assert.True(result.IsError);
        Assert.Equal(NFTManager.CollectQuantityOutOfRangeErrorCode, result.ErrorCode);
    }

    [Fact]
    public async Task ACollectIntoAnotherAvatarsInventoryIsRefusedBeforeTheInventoryIsTouched()
    {
        using var world = new NFTTestWorld();
        var caller = Guid.NewGuid();
        world.SignIn(caller);

        var asynchronous = await world.NFTs(caller).CollectNFTAsync(new CollectGeoNFTRequest { CollectedByAvatarId = Guid.NewGuid(), Quantity = 1 });
        var synchronous = world.NFTs(caller).CollectNFT(new CollectGeoNFTRequest { CollectedByAvatarId = Guid.NewGuid(), Quantity = 1 });
        var unbounded = await world.NFTs(caller).CollectNFTAsync(new CollectGeoNFTRequest { Quantity = int.MaxValue });

        Assert.Equal(NFTManager.CollectForbiddenErrorCode, asynchronous.ErrorCode);
        Assert.Equal(NFTManager.CollectForbiddenErrorCode, synchronous.ErrorCode);
        Assert.Equal(NFTManager.CollectQuantityOutOfRangeErrorCode, unbounded.ErrorCode);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task ACollectionSizeChangeByAnAvatarThatDidNotMintTheCollectionIsRefused()
    {
        using var world = new NFTTestWorld();
        var minter = Guid.NewGuid();
        var caller = Guid.NewGuid();
        world.Seed(minter, HolonType.Web3NFT, minter, new Dictionary<string, object> { [NFTManager.Web3TokenAddressKey] = "collection-mint" });
        world.SignIn(caller);

        var someoneElses = await world.NFTs(caller).SetCollectionSizeAsync("collection-mint", 10);
        var unknown = await world.NFTs(caller).SetCollectionSizeAsync("unknown-mint", 10);

        Assert.Equal(NFTManager.CollectionOwnerRequiredErrorCode, someoneElses.ErrorCode);
        Assert.Equal(NFTManager.CollectionOwnerRequiredErrorCode, unknown.ErrorCode);
    }

    [Fact]
    public async Task TheCollectionsMinterPassesTheOwnerCheck()
    {
        using var world = new NFTTestWorld();
        var minter = Guid.NewGuid();
        world.Seed(minter, HolonType.Web3NFT, minter, new Dictionary<string, object> { [NFTManager.Web3TokenAddressKey] = "collection-mint" });
        Assert.False((await world.NFTs(minter).RecordCollectionOwnerAsync("collection-mint", minter)).IsError);
        world.SignIn(minter);
        // A mint through OASIS also leaves the owner record; the minted record alone gives no right over a collection.
        Assert.False((await world.NFTs(minter).RecordCollectionOwnerAsync("collection-mint", minter)).IsError);

        // No Solana provider is registered here, so the call stops at the provider lookup: after the owner check.
        var result = await world.NFTs(minter).SetCollectionSizeAsync("collection-mint", 10);

        Assert.True(result.IsError);
        Assert.NotEqual(NFTManager.CollectionOwnerRequiredErrorCode, result.ErrorCode);
    }

    [Fact]
    public async Task ACollectionCreatedForAnotherAvatarIsRefused()
    {
        using var world = new NFTTestWorld();
        var caller = Guid.NewGuid();
        world.SignIn(caller);

        var result = await world.NFTs(caller).CreateWeb4NFTCollectionAsync(new CreateWeb4NFTCollectionRequest { Title = "c", CreatedBy = Guid.NewGuid() });
        var geo = await world.NFTs(caller).CreateWeb4GeoNFTCollectionAsyc(new CreateWeb4GeoNFTCollectionRequest { Title = "g", CreatedBy = Guid.NewGuid() });

        Assert.Equal(NFTManager.CollectionCreatorRequiredErrorCode, result.ErrorCode);
        Assert.Equal(NFTManager.CollectionCreatorRequiredErrorCode, geo.ErrorCode);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task ANewCollectionIsCreatedByTheCaller()
    {
        using var world = new NFTTestWorld();
        var caller = Guid.NewGuid();
        world.SignIn(caller);

        var result = await world.NFTs(caller).CreateWeb4NFTCollectionAsync(new CreateWeb4NFTCollectionRequest { Title = "mine" });

        Assert.False(result.IsError, $"{result.Message} {result.Exception}");
        var stored = Assert.Single(world.All().Where(h => h.HolonType == HolonType.Web4NFTCollection));
        Assert.Equal(caller, stored.CreatedByAvatarId);
    }
}

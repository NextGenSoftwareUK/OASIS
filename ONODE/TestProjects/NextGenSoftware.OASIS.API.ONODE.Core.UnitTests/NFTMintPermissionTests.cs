using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>A signed-in avatar that is not a Wizard mints only as itself and only into its own collections.</summary>
[Collection("ProviderManagerSingleton")]
public class NFTMintPermissionTests
{
    private const string Collection = "CoLLectionAddress111111111111111111111111111";

    private static MintWeb4NFTRequest Request(Guid mintedBy, string? collection = null) =>
        new() { MintedByAvatarId = mintedBy, NumberToMint = 1, CollectionPublicKey = collection };

    [Fact]
    public async Task MintingAsAnotherAvatarIsRefusedBeforeAnythingIsWritten()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignIn(user);

        var result = await world.NFTs(user).MintNftAsync(Request(Guid.NewGuid()));

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain(NFTManager.MintAsAnotherAvatarMessage);
        world.Writes.Should().Be(0);
    }

    [Fact]
    public async Task SomeoneElsesCollectionIsRefusedEvenWithAnImportedRecordForItsAddress()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignIn(user);
        // What an import of the on-chain NFT would leave: a record the caller created, carrying the address.
        world.Seed(user, HolonType.Web3NFT, metaData: new Dictionary<string, object> { ["NFT.NFTTokenAddress"] = Collection });
        var nfts = world.NFTs(user);

        (await nfts.RefuseCollectionUseAsync(Collection, user)).Should().Be(NFTManager.NotYourCollectionMessage);
        (await nfts.MintNftAsync(Request(user, Collection))).Message.Should().Contain(NFTManager.NotYourCollectionMessage);

        var perItem = Request(user);
        perItem.Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { CollectionPublicKey = Collection } };
        (await nfts.MintNftAsync(perItem)).Message.Should().Contain(NFTManager.NotYourCollectionMessage);
    }

    [Fact]
    public async Task OnlyTheRecordedOwnerAndWizardsMayUseACollection()
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var wizard = world.NewWizard();

        (await world.NFTs(owner).RecordCollectionOwnerAsync(Collection, owner)).IsError.Should().BeFalse();

        (await world.NFTs(owner).RefuseCollectionUseAsync(Collection, owner)).Should().BeNull();
        var other = Guid.NewGuid();
        (await world.NFTs(other).RefuseCollectionUseAsync(Collection, other)).Should().Be(NFTManager.NotYourCollectionMessage);
        (await world.NFTs(wizard).RefuseCollectionUseAsync(Collection, wizard)).Should().BeNull();
    }

    [Fact]
    public async Task AnOrdinarySaveCannotWriteACollectionOwnerRecord()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        var forged = new Holon(HolonType.Holon)
        {
            MetaData = new Dictionary<string, object>
            {
                ["oasisEntityType"] = "nftCollectionOwner", ["NFTCollectionAddress"] = Collection, ["NFTCollectionOwner"] = user.ToString("D")
            }
        };

        var saved = await new HolonManager(world.Provider, world.Dna).SaveHolonAsync((IHolon)forged, user);

        saved.IsError.Should().BeTrue();
        world.Writes.Should().Be(0);
    }

    [Fact]
    public async Task RemintingWithSomeoneElsesCollectionIsRefused()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignIn(user);
        var own = world.Seed(user, HolonType.Web4NFT);

        var result = await world.NFTs(user).RemintNftAsync(new RemintWeb4NFTRequest
        {
            Web4NFT = new NextGenSoftware.OASIS.API.Core.Objects.NFT.Web4NFT { Id = own.Id },
            Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { CollectionPublicKey = Collection } }
        });

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain(NFTManager.NotYourCollectionMessage);
    }

    private static MintWeb4NFTRequest OnChain(Guid mintedBy, ProviderType chain) => new()
    {
        MintedByAvatarId = mintedBy, NumberToMint = 1,
        OnChainProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(chain)
    };

    [Fact]
    public async Task AnotherChainIsRefusedToAPlanUserBeforeAnythingIsWritten()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignIn(user);
        var nfts = world.NFTs(user);

        var whole = await nfts.MintNftAsync(OnChain(user, ProviderType.EthereumOASIS));
        var oneItem = OnChain(user, ProviderType.SolanaOASIS);
        oneItem.Web3NFTs = new List<IMintWeb3NFTRequest>
        {
            new MintWeb3NFTRequest(), new MintWeb3NFTRequest { OnChainProvider = ProviderType.PolygonOASIS }
        };
        var mixed = await nfts.MintNftAsync(oneItem);
        var size = await nfts.SetCollectionSizeAsync(Collection, 1, ProviderType.EthereumOASIS);

        foreach (var (error, code, message, chain) in new[]
        {
            (whole.IsError, whole.ErrorCode, whole.Message, "Ethereum"),
            (mixed.IsError, mixed.ErrorCode, mixed.Message, "Polygon"),
            (size.IsError, size.ErrorCode, size.Message, "Ethereum")
        })
        {
            error.Should().BeTrue();
            code.Should().Be(NFTManager.ChainNotOnPlanErrorCode);
            message.Should().Be($"Minting on {chain} isn't available on your plan yet. Please choose Solana.");
        }
        world.Writes.Should().Be(0);
    }

    [Fact]
    public async Task APlanUserCannotHaveTheNodePayForAChainSave()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignIn(user);
        var nfts = world.NFTs(user);

        var onChain = OnChain(user, ProviderType.SolanaOASIS);
        onChain.StoreNFTMetaDataOnChain = true;
        var chainStore = OnChain(user, ProviderType.SolanaOASIS);
        chainStore.OffChainProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.EthereumOASIS);
        var oneItem = OnChain(user, ProviderType.SolanaOASIS);
        oneItem.Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest(), new MintWeb3NFTRequest { StoreNFTMetaDataOnChain = true } };

        foreach (var request in new[] { onChain, chainStore, oneItem })
        {
            var result = await nfts.MintNftAsync(request);
            result.ErrorCode.Should().Be(NFTManager.StorageNotOnPlanErrorCode);
            result.Message.Should().Be(NFTManager.StorageNotOnPlanMessage);
        }
        var placed = await nfts.MintAndPlaceWeb4GeoNFTAsync(new MintAndPlaceWeb4GeoSpatialNFTRequest
        {
            MintedByAvatarId = user,
            GeoNFTMetaDataProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.SolanaOASIS)
        });
        placed.ErrorCode.Should().Be(NFTManager.StorageNotOnPlanErrorCode);
        var published = await nfts.PlaceWeb4GeoNFTAsync(new PlaceWeb4GeoSpatialNFTRequest
        {
            PlacedByAvatarId = user,
            OriginalWeb4OASISNFTId = Guid.NewGuid(),
            GeoNFTMetaDataProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.EthereumOASIS)
        });
        published.ErrorCode.Should().Be(NFTManager.StorageNotOnPlanErrorCode);
        (await nfts.RefuseMintStorageAsync(false, new[] { ProviderType.MongoDBOASIS, ProviderType.IPFSOASIS })).Should().BeNull();
        world.Writes.Should().Be(0);

        var wizard = world.NewWizard();
        world.SignIn(wizard);
        (await world.NFTs(wizard).RefuseMintStorageAsync(true, new[] { ProviderType.EthereumOASIS })).Should().BeNull();
    }

    [Fact]
    public async Task TheAllowedChainsComeFromTheSettingAndWizardsMayUseAny()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        var wizard = world.NewWizard();
        world.SignIn(user);

        (await world.NFTs(user).RefuseMintChainAsync(new[] { ProviderType.SolanaOASIS })).Should().BeNull();
        world.Dna.OASIS.NFT.PaidPlanMintChains = new[] { "SolanaOASIS", "PolygonOASIS" };
        (await world.NFTs(user).RefuseMintChainAsync(new[] { ProviderType.PolygonOASIS })).Should().BeNull();
        (await world.NFTs(user).RefuseMintChainAsync(new[] { ProviderType.EthereumOASIS }))
            .Should().Be("Minting on Ethereum isn't available on your plan yet. Please choose Solana or Polygon.");

        world.SignIn(wizard);
        (await world.NFTs(wizard).RefuseMintChainAsync(new[] { ProviderType.EthereumOASIS })).Should().BeNull();
    }
}

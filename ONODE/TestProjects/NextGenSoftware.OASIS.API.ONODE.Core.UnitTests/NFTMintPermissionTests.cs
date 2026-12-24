using System.Linq;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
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
        world.SignInWithPlan(user);

        var result = await world.NFTs(user).MintNftAsync(Request(Guid.NewGuid()));

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain(NFTManager.MintAsAnotherAvatarMessage);
        world.Writes.Should().Be(0);
    }

    // A host that forgets the plan check gets a refusal, however the avatar and the request are filled in.
    [Fact]
    public async Task ANonWizardIsRefusedUnlessThePlanCheckPassedForThatAvatar()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignIn(user);
        // A pass for another avatar does not count.
        NextGenSoftware.OASIS.API.Core.OASISRequestContext.RecordNftMintPlanCheck(Guid.NewGuid());

        var refused = await world.NFTs(user).MintNftAsync(Request(user));

        refused.ErrorCode.Should().Be(NFTManager.MintPlanRequiredErrorCode);
        refused.Message.Should().Be(NextGenSoftware.OASIS.API.Core.Services.Subscriptions.NftMintPlanRule.PlanRequiredMessage);
        world.Writes.Should().Be(0);

        world.SignInWithPlan(user);
        (await world.NFTs(user).MintNftAsync(Request(user))).ErrorCode.Should().NotBe(NFTManager.MintPlanRequiredErrorCode);
    }

    // A collection needs both the minted record and the owner record; an older one with only one of them is explained.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOlderCollectionWithOneRecordMissingIsRefusedWithAnExplanation(bool hasMintedRecord)
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        world.SignInWithPlan(owner);
        if (hasMintedRecord)
            world.Seed(owner, HolonType.Web3NFT, metaData: new Dictionary<string, object> { ["NFT.NFTTokenAddress"] = Collection });
        else
            (await world.NFTs(owner).RecordCollectionOwnerAsync(Collection, owner)).IsError.Should().BeFalse();

        var message = await world.NFTs(owner).RefuseCollectionUseAsync(Collection, owner);

        message.Should().Contain("no complete record").And.Contain("contact support");
    }

    [Fact]
    public async Task SomeoneElsesCollectionIsRefusedEvenWithAnImportedRecordForItsAddress()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignInWithPlan(user);
        // What an import of the on-chain NFT would leave: a record the caller created, carrying the address.
        world.Seed(user, HolonType.Web3NFT, metaData: new Dictionary<string, object> { ["NFT.NFTTokenAddress"] = Collection });
        var nfts = world.NFTs(user);

        (await nfts.RefuseCollectionUseAsync(Collection, user)).Should().Contain("Only the avatar that minted collection");
        (await nfts.MintNftAsync(Request(user, Collection))).Message.Should().Contain("Only the avatar that minted collection");

        var perItem = Request(user);
        perItem.Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { CollectionPublicKey = Collection } };
        (await nfts.MintNftAsync(perItem)).Message.Should().Contain("Only the avatar that minted collection");
    }

    [Fact]
    public async Task OnlyTheRecordedOwnerAndWizardsMayUseACollection()
    {
        using var world = new NFTTestWorld();
        var owner = Guid.NewGuid();
        var wizard = world.NewWizard();

        (await world.NFTs(owner).RecordCollectionOwnerAsync(Collection, owner)).IsError.Should().BeFalse();
        world.Seed(owner, HolonType.Web3NFT, metaData: new Dictionary<string, object> { ["NFT.NFTTokenAddress"] = Collection });

        (await world.NFTs(owner).RefuseCollectionUseAsync(Collection, owner)).Should().BeNull();
        var other = Guid.NewGuid();
        (await world.NFTs(other).RefuseCollectionUseAsync(Collection, other)).Should().Contain("Only the avatar that minted collection");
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
        world.SignInWithPlan(user);
        var own = world.Seed(user, HolonType.Web4NFT);

        var result = await world.NFTs(user).RemintNftAsync(new RemintWeb4NFTRequest
        {
            Web4NFT = new NextGenSoftware.OASIS.API.Core.Objects.NFT.Web4NFT { Id = own.Id },
            Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { CollectionPublicKey = Collection } }
        });

        result.IsError.Should().BeTrue();
        result.Message.Should().Contain("Only the avatar that minted collection");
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
        world.SignInWithPlan(user);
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
        world.SignInWithPlan(user);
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
        (await nfts.RefuseMintStorageAsync(false, new[] { ProviderType.MongoDBOASIS, ProviderType.IPFSOASIS })).Should().BeNull();
        world.Writes.Should().Be(0);

        var wizard = world.NewWizard();
        world.SignIn(wizard);
        (await world.NFTs(wizard).RefuseMintStorageAsync(true, new[] { ProviderType.EthereumOASIS })).Should().BeNull();
    }

    /// <summary>Every route that saves to a store the caller names, called with that store.</summary>
    private static IEnumerable<(string Route, Func<Task<(string? Code, bool Error)>> Call)> NamedStoreRoutes(
        NFTManager nfts, Guid user, ProviderType store)
    {
        static (string?, bool) Outcome<T>(NextGenSoftware.OASIS.Common.OASISResult<T> result) => (result.ErrorCode, result.IsError);
        NextGenSoftware.Utilities.EnumValue<ProviderType> Named() => new(store);
        ImportWeb3NFTRequest Import() => new() { ImportedByAvatarId = user, OffChainProvider = Named() };
        PlaceWeb4GeoSpatialNFTRequest Place() => new()
        {
            PlacedByAvatarId = user, OriginalWeb4OASISNFTId = Guid.NewGuid(), GeoNFTMetaDataProvider = Named(),
            OriginalWeb4OASISNFTOffChainProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.MongoDBOASIS)
        };

        yield return ("import-web3-nft", async () => Outcome(await nfts.ImportWeb3NFTAsync(Import())));
        yield return ("import-web3-nft, sync", async () => Outcome(await nfts.ImportWeb3NFT(Import())));
        yield return ("import-web4-nft", async () => Outcome(await nfts.ImportWeb4NFTAsync(user, new Web4NFT(), store)));
        yield return ("import geo nft", async () => Outcome(await nfts.ImportWeb4GeoNFTAsync(user, new Web4OASISGeoSpatialNFT(), store)));
        yield return ("place-geo-nft", async () => Outcome(await nfts.PlaceWeb4GeoNFTAsync(Place())));
        yield return ("place-geo-nft, sync", () => Task.FromResult(Outcome(nfts.PlaceWeb4GeoNFT(Place()))));
        yield return ("update-web4-nft", async () => Outcome(await nfts.UpdateWeb4NFTAsync(
            new UpdateWeb4NFTRequest { Id = Guid.NewGuid(), ModifiedByAvatarId = user }, store)));
        yield return ("update-web4-geo-nft", async () => Outcome(await nfts.UpdateWeb4GeoNFTAsync(
            new UpdateWeb4GeoNFTRequest { Id = Guid.NewGuid(), ModifiedByAvatarId = user }, store)));
    }

    [Fact]
    public async Task APlanUserCannotNameAChainAsTheStoreOfAnImportPlacementOrUpdate()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignInWithPlan(user);

        foreach (var (route, call) in NamedStoreRoutes(world.NFTs(user), user, ProviderType.SolanaOASIS))
            (await call()).Code.Should().Be(NFTManager.StorageNotOnPlanErrorCode, route);
        world.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(ProviderType.Default, false)]
    [InlineData(ProviderType.None, false)]
    [InlineData(ProviderType.MongoDBOASIS, false)]
    [InlineData(ProviderType.SolanaOASIS, true)]
    public async Task OrdinaryStoresStayOpenToEveryoneAndAWizardMayNameAChain(ProviderType store, bool wizardOnly)
    {
        using var world = new NFTTestWorld();
        var caller = wizardOnly ? world.NewWizard() : Guid.NewGuid();
        world.SignIn(caller);

        foreach (var (route, call) in NamedStoreRoutes(world.NFTs(caller), caller, store))
            (await call()).Code.Should().NotBe(NFTManager.StorageNotOnPlanErrorCode, route);
    }

    [Fact]
    public async Task TheAllowedChainsComeFromTheSettingAndWizardsMayUseAny()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        var wizard = world.NewWizard();
        world.SignInWithPlan(user);

        (await world.NFTs(user).RefuseMintChainAsync(new[] { ProviderType.SolanaOASIS })).Should().BeNull();
        world.Dna.OASIS.NFT.PaidPlanMintChains = new[] { "SolanaOASIS", "PolygonOASIS" };
        (await world.NFTs(user).RefuseMintChainAsync(new[] { ProviderType.PolygonOASIS })).Should().BeNull();
        (await world.NFTs(user).RefuseMintChainAsync(new[] { ProviderType.EthereumOASIS }))
            .Should().Be("Minting on Ethereum isn't available on your plan yet. Please choose Solana or Polygon.");

        world.SignIn(wizard);
        (await world.NFTs(wizard).RefuseMintChainAsync(new[] { ProviderType.EthereumOASIS })).Should().BeNull();
    }

    [Fact]
    public async Task WhilePaidPlanMintingIsOffOnlyWizardsMint()
    {
        using var world = new NFTTestWorld();
        world.Dna.OASIS.NFT.PaidPlanMintingEnabled = false;
        var user = Guid.NewGuid();
        world.SignInWithPlan(user);

        var result = await world.NFTs(user).MintNftAsync(Request(user));

        result.ErrorCode.Should().Be(NFTManager.PaidMintingNotAvailableErrorCode);
        result.Message.Should().Be(NFTManager.PaidMintingNotAvailableMessage);
        world.Writes.Should().Be(0);

        var wizard = world.NewWizard();
        world.SignIn(wizard);
        (await world.NFTs(wizard).MintNftAsync(Request(wizard))).ErrorCode.Should().NotBe(NFTManager.PaidMintingNotAvailableErrorCode);
    }

    [Fact]
    public void PaidPlanMintingIsOffUntilTheSettingTurnsItOn() =>
        new NextGenSoftware.OASIS.API.DNA.NFTSettings().PaidPlanMintingEnabled.Should().BeFalse();

    [Fact]
    public async Task OneRequestCreatesAtMostTheMaximumForTheCaller()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        var wizard = world.NewWizard();
        world.SignInWithPlan(user);
        var nfts = world.NFTs(user);

        var tooMany = Request(user);
        tooMany.NumberToMint = 11;
        var result = await nfts.MintNftAsync(tooMany);
        result.ErrorCode.Should().Be(NFTManager.MintQuantityOutOfRangeErrorCode);
        result.Message.Should().Contain("at most 10");

        var perEntry = Request(user);
        perEntry.Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { NumberToMint = 6 }, new MintWeb3NFTRequest { NumberToMint = 5 } };
        (await nfts.MintNftAsync(perEntry)).ErrorCode.Should().Be(NFTManager.MintQuantityOutOfRangeErrorCode);
        world.Writes.Should().Be(0);

        var atTheLimit = Request(user);
        atTheLimit.NumberToMint = 10;
        (await nfts.MintNftAsync(atTheLimit)).ErrorCode.Should().NotBe(NFTManager.MintQuantityOutOfRangeErrorCode);

        world.SignIn(wizard);
        var overTheServerLimit = Request(wizard);
        overTheServerLimit.NumberToMint = 1025;
        var refused = await world.NFTs(wizard).MintNftAsync(overTheServerLimit);
        refused.ErrorCode.Should().Be(NFTManager.MintQuantityOutOfRangeErrorCode);
        refused.Message.Should().Contain("1024");
    }

    [Fact]
    public void EveryNftARequestWouldCreateIsCounted()
    {
        var unset = new MintWeb3NFTRequest();
        static long Count(int number, params IMintWeb3NFTRequest[] entries) =>
            NFTManager.CountPlannedMints(new MintWeb4NFTRequest { NumberToMint = number, Web3NFTs = entries.ToList() });

        Count(7).Should().Be(7);
        Count(5, new MintWeb3NFTRequest { NumberToMint = 1 }).Should().Be(5);
        // An entry without a count may take the one an earlier entry set.
        Count(3, new MintWeb3NFTRequest { NumberToMint = 100 }, unset, unset).Should().Be(300);
        Count(int.MaxValue, unset, unset).Should().BeGreaterThan(int.MaxValue);
    }

    // The REST filter picks the status from the code, so placing a geo-NFT must carry the mint's code through.
    [Fact]
    public async Task MintingAndPlacingAGeoNftKeepsTheCodeOfARefusedMint()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignInWithPlan(user);

        var result = await world.NFTs(user).MintAndPlaceWeb4GeoNFTAsync(
            new MintAndPlaceWeb4GeoSpatialNFTRequest
            {
                MintedByAvatarId = user,
                NumberToMint = 1,
                OnChainProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.EthereumOASIS),
                OffChainProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.MongoDBOASIS)
            });

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(NFTManager.ChainNotOnPlanErrorCode);
        world.Writes.Should().Be(0);
    }

    // An order already paid for must be delivered, whoever bought it, on whichever chain, however many parcels.
    [Theory]
    [InlineData(1, ProviderType.SolanaOASIS, true)]
    [InlineData(25, ProviderType.SolanaOASIS, true)]
    [InlineData(1, ProviderType.EthereumOASIS, true)]
    [InlineData(1024, ProviderType.EthereumOASIS, true)]
    // The background worker delivers with no request in progress.
    [InlineData(1, ProviderType.SolanaOASIS, false)]
    [InlineData(25, ProviderType.EthereumOASIS, false)]
    public async Task APaidOrderReachesTheChainForABuyerWhoMayNotMintThemselves(int parcels, ProviderType chain, bool duringARequest)
    {
        using var world = new NFTTestWorld();
        world.Dna.OASIS.NFT.PaidPlanMintingEnabled = false;
        var buyer = Guid.NewGuid();
        if (duringARequest)
            world.SignIn(buyer);
        var minted = 0;
        var provider = new Moq.Mock<IOASISNFTProvider>();
        // A real chain provider is also a blockchain storage provider, which the ERC standard check looks for.
        provider.As<IOASISBlockchainStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new NextGenSoftware.Utilities.EnumValue<ProviderType>(chain);
        provider.Object.ProviderCategory = new NextGenSoftware.Utilities.EnumValue<ProviderCategory>(
            chain == ProviderType.EthereumOASIS ? ProviderCategory.EVMBlockchain : ProviderCategory.Blockchain);
        provider.Setup(x => x.IsProviderActivated).Returns(true);
        provider.Setup(x => x.MintNFTAsync(Moq.It.IsAny<IMintWeb3NFTRequest>())).ReturnsAsync(() =>
        {
            minted++;
            // The delivery is the node's own work, so what the buyer may write to does not limit it.
            NextGenSoftware.OASIS.API.Core.OASISRequestContext.IsNodeWork.Should().BeTrue();
            return new NextGenSoftware.OASIS.Common.OASISResult<IWeb3NFTTransactionResponse> { IsError = true, Message = "chain unavailable" };
        });
        ProviderManager.Instance.RegisterProvider(provider.Object);
        try
        {
            MintWeb4NFTRequest Order() => new()
            {
                MintedByAvatarId = buyer, NumberToMint = parcels, SendToAddressAfterMinting = "buyer-wallet", Title = "OLAND order", Description = "parcels", Symbol = "OLAND", MetaData = new Dictionary<string, string>(),
                Tags = new List<string>(), JSONMetaDataURL = "https://example.invalid/metadata.json",
                OnChainProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(chain),
                OffChainProvider = new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
                NFTOffChainMetaType = new NextGenSoftware.Utilities.EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.ExternalJSONURL),
                NFTStandardType = new NextGenSoftware.Utilities.EnumValue<NFTStandardType>(chain == ProviderType.SolanaOASIS ? NFTStandardType.SPL : NFTStandardType.ERC721)
            };

            // The same request sent as an ordinary mint is refused: nothing in a request makes it a paid order.
            var asked = await world.NFTs(buyer).MintNftAsync(Order());
            asked.ErrorCode.Should().NotBeNullOrEmpty();
            minted.Should().Be(0);

            var delivered = await world.NFTs(buyer).MintPaidOrderNftAsync(Order());
            delivered.Message.Should().Contain("chain unavailable", "{0}", delivered.DetailedMessage);
            minted.Should().BeGreaterThan(0);

            // And the exemption ends with the delivery.
            NextGenSoftware.OASIS.API.Core.OASISRequestContext.IsNodeWork.Should().BeFalse();
            world.SignIn(buyer);
            (await world.NFTs(buyer).MintNftAsync(Order())).ErrorCode.Should().Be(NFTManager.PaidMintingNotAvailableErrorCode);
        }
        finally
        {
            ProviderManager.Instance.UnRegisterProvider(chain);
        }
    }
}

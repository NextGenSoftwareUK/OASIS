using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// One rule admits every mint path before any mint list is built or any provider is called: the caller must be a
/// Wizard or have an active paid plan, and one request may create at most the node's maximum number of NFTs (1024 by default). The requests use
/// an ERC721 standard on Sui, which the request validation refuses before any provider work, so an admitted request
/// shows that validation message and nothing reaches a chain.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class NFTMintRulesTests
{
    private const string PlanRefusal = NextGenSoftware.OASIS.API.Core.Services.Subscriptions.NftMintPlanRule.PlanRequiredMessage;

    // A world with no paid plan check set, so only a Wizard may mint unless a test sets one.
    private static NFTTestWorld ClosedToPaidPlans() => new();

    private static MintWeb4NFTRequest Request(Guid mintedBy, int numberToMint, params IMintWeb3NFTRequest[] entries) => new()
    {
        MintedByAvatarId = mintedBy,
        NumberToMint = numberToMint,
        Title = "mint rules",
        ImageUrl = "https://example.invalid/nft.png",
        OnChainProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
        OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
        NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.ERC721),
        NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.OASIS),
        Web3NFTs = entries.Length == 0 ? null! : entries.ToList()
    };

    [Fact]
    public async Task ACallerWhoIsNotAWizardIsRefusedBeforeTheMintListIsBuilt()
    {
        using var world = ClosedToPaidPlans();
        var user = Guid.NewGuid();
        world.SignIn(user);
        OASISRequestContext.PaidPlanCheck = () => Task.FromResult<bool?>(false);
        var request = Request(user, 3);

        var result = await world.NFTs(user).MintNftAsync(request);

        Assert.True(result.IsError);
        Assert.Contains(PlanRefusal, result.Message);
        Assert.Null(request.Web3NFTs);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task AMintWithNoCallerIsRefused()
    {
        using var world = ClosedToPaidPlans();
        var request = Request(Guid.NewGuid(), 1);

        var result = await world.NFTs(Guid.Empty).MintNftAsync(request);

        Assert.True(result.IsError);
        Assert.Contains(PlanRefusal, result.Message);
        Assert.Null(request.Web3NFTs);
    }

    [Fact]
    public async Task TheStoredRoleDecidesWhenTheRequestCarriesOnlyTheCallersId()
    {
        using var world = ClosedToPaidPlans();
        var user = Guid.NewGuid();
        var wizard = world.NewWizard();

        OASISRequestContext.CurrentAvatarId = user;
        var refused = await world.NFTs(Guid.Empty).MintNftAsync(Request(user, 1));
        OASISRequestContext.CurrentAvatarId = wizard;
        var admitted = await world.NFTs(Guid.Empty).MintNftAsync(Request(wizard, 1));

        Assert.Contains(PlanRefusal, refused.Message);
        Assert.True(admitted.IsError);
        Assert.Contains("SuiObject", admitted.Message);
    }

    [Fact]
    public async Task AWizardIsAdmitted()
    {
        using var world = ClosedToPaidPlans();
        var wizard = world.NewWizard();
        world.SignIn(wizard);

        var result = await world.NFTs(wizard).MintNftAsync(Request(wizard, 2));

        Assert.True(result.IsError);
        Assert.DoesNotContain(PlanRefusal, result.Message);
        Assert.Contains("SuiObject", result.Message);
    }

    [Theory]
    [InlineData(1025)]
    [InlineData(int.MaxValue)]
    public async Task ARequestAboveTheMaximumIsRefusedBeforeTheMintListIsBuilt(int numberToMint)
    {
        using var world = ClosedToPaidPlans();
        var wizard = world.NewWizard();
        world.SignIn(wizard);
        var request = Request(wizard, numberToMint);

        var result = await world.NFTs(wizard).MintNftAsync(request);

        Assert.True(result.IsError);
        Assert.Contains("1024", result.Message);
        Assert.Null(request.Web3NFTs);
    }

    [Fact]
    public async Task ExplicitEntriesCountTowardTheMaximum()
    {
        using var world = ClosedToPaidPlans();
        var wizard = world.NewWizard();
        world.SignIn(wizard);
        var first = new MintWeb3NFTRequest { NumberToMint = 1024 };
        var second = new MintWeb3NFTRequest { NumberToMint = 0 };
        var request = Request(wizard, 1, first, second);

        var result = await world.NFTs(wizard).MintNftAsync(request);

        Assert.True(result.IsError);
        Assert.Contains("1025", result.Message);
        Assert.Equal(2, request.Web3NFTs.Count);
        Assert.Equal(0, second.NumberToMint);
    }

    [Fact]
    public async Task AnEntryWithoutItsOwnCountMintsTheRequestCount()
    {
        using var world = ClosedToPaidPlans();
        var wizard = world.NewWizard();
        world.SignIn(wizard);
        // 600 from the entry, which inherits the request's count, plus 599 single-NFT entries to make 600 entries.
        var request = Request(wizard, 600, new MintWeb3NFTRequest { NumberToMint = null });

        var result = await world.NFTs(wizard).MintNftAsync(request);

        Assert.True(result.IsError);
        Assert.Contains("1199", result.Message);
        Assert.Single(request.Web3NFTs);
    }

    [Fact]
    public async Task MintAndPlaceGeoNftFollowsTheSameRule()
    {
        using var world = ClosedToPaidPlans();
        var user = Guid.NewGuid();
        world.SignIn(user);
        OASISRequestContext.PaidPlanCheck = () => Task.FromResult<bool?>(false);

        var result = await world.NFTs(user).MintAndPlaceWeb4GeoNFTAsync(new MintAndPlaceWeb4GeoSpatialNFTRequest
        {
            MintedByAvatarId = user, NumberToMint = 1, Title = "geo", ImageUrl = "https://example.invalid/geo.png",
            OnChainProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
            OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
            GeoNFTMetaDataProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
            NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.ERC721),
            NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.OASIS)
        });

        Assert.True(result.IsError);
        Assert.Contains(PlanRefusal, result.Message);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task AnOnChainCollectionMintFollowsTheSameRule()
    {
        using var world = ClosedToPaidPlans();
        var user = Guid.NewGuid();
        world.SignIn(user);
        OASISRequestContext.PaidPlanCheck = () => Task.FromResult<bool?>(false);

        var result = await world.NFTs(user).MintOnChainCollectionNFTAsync(new MintOnChainCollectionNFTRequest
        {
            MintedByAvatarId = user, NumberToMint = 1, InitialSize = 10, Title = "collection", ImageUrl = "https://example.invalid/c.png",
            OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
            NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.ERC721),
            NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.OASIS)
        }, ProviderType.SuiOASIS);

        Assert.True(result.IsError);
        Assert.Contains(PlanRefusal, result.Message);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task ARemintByACallerWhoIsNotAWizardIsRefused()
    {
        using var world = ClosedToPaidPlans();
        var user = Guid.NewGuid();
        world.SignIn(user);
        OASISRequestContext.PaidPlanCheck = () => Task.FromResult<bool?>(false);
        var nft = world.Seed(user, HolonType.Web4NFT);
        var before = world.Snapshot(nft.Id);

        var result = await world.NFTs(user).RemintNftAsync(new RemintWeb4NFTRequest
        {
            Web4NFT = new Web4NFT { Id = nft.Id, MintedByAvatarId = user, Title = "replaced" },
            Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { NumberToMint = 1 } }
        });

        Assert.True(result.IsError);
        Assert.Contains(PlanRefusal, result.Message);
        Assert.Equal(before, world.Snapshot(nft.Id));
        Assert.Equal(0, world.Writes);
    }

    // A remint passes one request through all its entries: an entry with no count mints the one before it.
    [Fact]
    public async Task ARemintCountsWhatAnEntryWithNoCountTakesFromTheOneBefore()
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignIn(user);
        var entries = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { NumberToMint = 6 }, new MintWeb3NFTRequest() };

        // The request cap: 12 on a plan that allows 10.
        var result = await world.NFTs(user).RemintNftAsync(new RemintWeb4NFTRequest
        {
            Web4NFT = new Web4NFT { Id = Guid.NewGuid() },
            Web3NFTs = entries
        });

        Assert.Equal(NFTManager.MintQuantityOutOfRangeErrorCode, result.ErrorCode);
        Assert.Equal(0, world.Writes);

        // The monthly limit is asked for the same 12.
        var planned = NFTManager.PlanByMeter(world.NFTs(user).RemintItems(entries, ProviderType.SuiOASIS));
        Assert.Equal(12, planned.Sum(x => x.Count));
    }

    [Theory]
    [InlineData(new[] { -1, -1, -1 }, 9)]
    [InlineData(new[] { 100, -1 }, 200)]
    [InlineData(new[] { -1, 100 }, 102)]
    [InlineData(new[] { 0, -1 }, 2)]
    public void EachRemintEntryIsCountedAsItWillBeMinted(int[] counts, long minted)
    {
        // -1 stands for an entry that does not say.
        var entries = counts.Select(n => (IMintWeb3NFTRequest)new MintWeb3NFTRequest { NumberToMint = n < 0 ? null : n }).ToList();

        Assert.Equal(minted, NFTManager.CountPlannedRemints(entries));
    }

    [Fact]
    public async Task ARemintAboveTheMaximumIsRefused()
    {
        using var world = ClosedToPaidPlans();
        var wizard = world.NewWizard();
        world.SignIn(wizard);

        var result = await world.NFTs(wizard).RemintNftAsync(new RemintWeb4NFTRequest
        {
            Web4NFT = new Web4NFT { Id = Guid.NewGuid() },
            // One entry with its own count of 1025: one more than the default maximum.
            Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { NumberToMint = 1025 } }
        });

        Assert.True(result.IsError);
        Assert.Contains("1024", result.Message);
        Assert.Equal(0, world.Writes);
    }

    [Theory]
    [InlineData(HolonType.Holon)]
    [InlineData(HolonType.Web4NFTCollection)]
    [InlineData(HolonType.Web3NFT)]
    public async Task ARemintOfARecordThatIsNotAStoredWeb4NftFindsNothingAndChangesNothing(HolonType type)
    {
        using var world = ClosedToPaidPlans();
        var wizard = world.NewWizard();
        world.SignIn(wizard);
        var other = world.Seed(Guid.NewGuid(), type);
        var before = world.Snapshot(other.Id);

        var result = await world.NFTs(wizard).RemintNftAsync(new RemintWeb4NFTRequest
        {
            Web4NFT = new Web4NFT { Id = other.Id, MintedByAvatarId = wizard, Title = "replaced" },
            Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { NumberToMint = 1 } }
        });

        Assert.True(result.IsError);
        Assert.Equal(OASISResultErrorCodes.RecordNotFound, result.ErrorCode);
        Assert.Equal(before, world.Snapshot(other.Id));
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task AGeoRemintOfARecordThatIsNotAStoredGeoNftFindsNothing()
    {
        using var world = ClosedToPaidPlans();
        var wizard = world.NewWizard();
        world.SignIn(wizard);
        var plain = world.Seed(Guid.NewGuid(), HolonType.Web4NFT);
        var before = world.Snapshot(plain.Id);

        var result = await world.NFTs(wizard).RemintGeoNftAsync(new RemintWeb4GeoNFTRequest
        {
            Web4GeoNFT = new Web4OASISGeoSpatialNFT { Id = plain.Id, MintedByAvatarId = wizard },
            Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { NumberToMint = 1 } }
        });

        Assert.True(result.IsError);
        Assert.Equal(OASISResultErrorCodes.RecordNotFound, result.ErrorCode);
        Assert.Equal(before, world.Snapshot(plain.Id));
    }
}

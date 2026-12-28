using System.Text.Json;
using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>After a remint the stored record, loaded again, lists the old and the new NFTs and has lost nothing.</summary>
[Collection("ProviderManagerSingleton")]
public sealed class NFTRemintRecordTests
{
    [Fact]
    public async Task ARemintedGeoNftKeepsEveryGeoFieldAndListsEveryNft() => await WithAChain(async (world, wizard) =>
    {
        // Every geo field differs from its default, so a lost one cannot pass for kept.
        var seeded = new Web4OASISGeoSpatialNFT
        {
            PlacedByAvatarId = wizard, OriginalWeb4OASISNFTId = Guid.NewGuid(), PlacedOn = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc),
            GeoNFTMetaDataProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS), Lat = 51.5074, Long = -0.1278,
            AllowOtherPlayersToAlsoCollect = false, PermSpawn = false, GlobalSpawnQuantity = 7, PlayerSpawnQuantity = 3, RespawnDurationInSeconds = 123,
            Nft3DObject = new byte[] { 1, 2, 3 }, Nft3DObjectURI = "https://example.invalid/object.glb",
            Nft2DSprite = new byte[] { 4, 5 }, Nft2DSpriteURI = "https://example.invalid/sprite.png",
            SuccessMessageWhenCollected = "Found it", SpawnInSafeZone = false, SpawnNearPlayer = true,
            SpawnWithinXMetersFromPlayer = 11, SpawnXMetersAwayFromPlayer = 12, IsVisibleOnMap = false
        };
        Fill(seeded, wizard);
        var holon = new Holon(HolonType.Web4GeoNFT) { Id = seeded.Id, Name = "Original", CreatedByAvatarId = wizard };
        holon.MetaData["GEONFT.WEB4GEONFT"] = JsonSerializer.Serialize((IWeb4GeoSpatialNFT)seeded);
        world.Put(holon);

        var reminted = await world.NFTs(wizard).RemintGeoNftAsync(new RemintWeb4GeoNFTRequest
        {
            Web4GeoNFT = new Web4OASISGeoSpatialNFT { Id = seeded.Id }, Web3NFTs = TwoMore(), SendToAddressAfterMinting = "buyer-wallet"
        });
        reminted.IsError.Should().BeFalse(reminted.Message);
        var loaded = await world.NFTs(wizard).LoadWeb4GeoNftAsync(seeded.Id);

        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Web3NFTs.Select(x => x.NFTTokenAddress).Should().BeEquivalentTo("asset-original", "asset-1", "asset-2");
        foreach (var field in typeof(IWeb4GeoSpatialNFT).GetProperties())
            field.GetValue(loaded.Result).Should().BeEquivalentTo(field.GetValue(seeded), field.Name);
        loaded.Result.Title.Should().Be("Original");
        loaded.Result.ImageUrl.Should().Be(seeded.ImageUrl);
    });

    [Fact]
    public async Task ARemintedNftListsEveryNft() => await WithAChain(async (world, wizard) =>
    {
        var seeded = new Web4NFT();
        Fill(seeded, wizard);
        var holon = new Holon(HolonType.Web4NFT) { Id = seeded.Id, Name = "Original", CreatedByAvatarId = wizard };
        holon.MetaData["NFT.WEB4NFT"] = JsonSerializer.Serialize((IWeb4NFT)seeded);
        world.Put(holon);

        var reminted = await world.NFTs(wizard).RemintNftAsync(new RemintWeb4NFTRequest
        {
            Web4NFT = new Web4NFT { Id = seeded.Id }, Web3NFTs = TwoMore(), SendToAddressAfterMinting = "buyer-wallet"
        });
        reminted.IsError.Should().BeFalse(reminted.Message);
        var loaded = await world.NFTs(wizard).LoadWeb4NftAsync(seeded.Id);

        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Web3NFTs.Select(x => x.NFTTokenAddress).Should().BeEquivalentTo("asset-original", "asset-1", "asset-2");
        loaded.Result.Title.Should().Be("Original");
        loaded.Result.ImageUrl.Should().Be(seeded.ImageUrl);
        world.Load(seeded.Id).MetaData.Should().NotContainKey("GEONFT.WEB4GEONFT");
    });

    private static IList<IMintWeb3NFTRequest> TwoMore()
        => new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { NumberToMint = 1 }, new MintWeb3NFTRequest { NumberToMint = 1 } };

    private static void Fill(Web4NFT nft, Guid creator)
    {
        nft.Id = Guid.NewGuid();
        nft.MintedByAvatarId = creator;
        nft.Title = "Original";
        nft.Description = "original";
        nft.Symbol = "OR";
        nft.ImageUrl = "https://example.invalid/image.png";
        nft.JSONMetaDataURL = "https://example.invalid/metadata.json";
        nft.MetaData = new Dictionary<string, string>();
        nft.Tags = new List<string>();
        nft.OnChainProvider = new EnumValue<ProviderType>(ProviderType.HashgraphOASIS);
        nft.OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
        nft.NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.ExternalJSONURL);
        nft.NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.HederaHTS);
        nft.Web3NFTs = new List<Web3NFT> { new() { Id = Guid.NewGuid(), NFTTokenAddress = "asset-original", MetaData = new Dictionary<string, string>() } };
    }

    private static async Task WithAChain(Func<NFTTestWorld, Guid, Task> test)
    {
        using var world = new NFTTestWorld();
        var wizard = world.NewWizard();
        world.SignIn(wizard);
        var provider = new Mock<IOASISNFTProvider>();
        provider.As<IOASISBlockchainStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.HashgraphOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Blockchain);
        provider.Setup(x => x.IsProviderActivated).Returns(true);
        int number = 0;
        provider.Setup(x => x.MintNFTAsync(It.IsAny<IMintWeb3NFTRequest>())).ReturnsAsync(() =>
        {
            number++;
            return new OASISResult<IWeb3NFTTransactionResponse>
            {
                Result = new Web3NFTTransactionResponse
                {
                    TransactionResult = $"mint-{number}",
                    Web3NFT = new Web3NFT { Id = Guid.NewGuid(), NFTTokenAddress = $"asset-{number}", OASISMintWalletAddress = "sender", MetaData = new Dictionary<string, string>() }
                }
            };
        });
        provider.Setup(x => x.SendNFTAsync(It.IsAny<ISendWeb3NFTRequest>()))
            .ReturnsAsync(() => new OASISResult<IWeb3NFTTransactionResponse> { Result = new Web3NFTTransactionResponse { TransactionResult = "send" } });
        ProviderManager.Instance.RegisterProvider(provider.Object);
        try
        {
            await test(world, wizard);
        }
        finally
        {
            ProviderManager.Instance.UnRegisterProvider(ProviderType.HashgraphOASIS);
        }
    }
}

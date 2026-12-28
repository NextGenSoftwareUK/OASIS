using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;
using NftModels = NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.NFT;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests;

/// <summary>
/// What the mint routes keep of a request, saved to and loaded from a real MongoDB. Only the chain is stood in for.
/// MongoDB must be a throwaway local replica set (OASIS_MONGO_CONFORMANCE_URI).
/// </summary>
[Collection("ProviderManager")]
public sealed class NftMintRouteRequestTests : IDisposable
{
    private readonly Guid _wizard = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private MongoDBOASIS _provider = null!;

    [Fact]
    public async Task AGeoNftKeepsItsExactPosition()
    {
        await StartAsync();

        var result = await Controller().MintAndPlaceGeoNFTAsync(Geo(null));

        result.IsError.Should().BeFalse(result.Message);
        var stored = await new NFTManager(_provider, _wizard, ProviderManager.Instance.OASISDNA)
            .LoadWeb4GeoNftAsync(result.Result.Id);
        stored.IsError.Should().BeFalse(stored.Message);
        (stored.Result.Lat, stored.Result.Long).Should().Be((51.5074, -0.1278));
    }

    [Fact]
    public async Task AWizardMintsAndPlacesForAnotherAvatar()
    {
        await StartAsync();

        var result = await Controller().MintAndPlaceGeoNFTAsync(Geo(_other.ToString("D")));

        result.IsError.Should().BeFalse(result.Message);
        result.Result.MintedByAvatarId.Should().Be(_other);
        result.Result.PlacedByAvatarId.Should().Be(_other);
    }

    [Fact]
    public async Task TheMintRouteKeepsTagsRoyaltyAndSaleFieldsAndTheNamedMinter()
    {
        await StartAsync();
        var request = Fill(new NftModels.MintNFTTransactionRequest(), _other.ToString("D"));
        request.Tags = new List<string> { "one", "two" };
        request.RoyaltyPercentage = 5;
        request.IsForSale = true;
        request.SaleStartDate = new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        request.SaleEndDate = new DateTime(2027, 2, 3, 0, 0, 0, DateTimeKind.Utc);

        var result = await Controller().MintNftAsync(request);

        result.IsError.Should().BeFalse(result.Message);
        result.Result.MintedByAvatarId.Should().Be(_other);
        result.Result.Tags.Should().Contain(new[] { "one", "two" });
        result.Result.RoyaltyPercentage.Should().Be(5);
        result.Result.IsForSale.Should().BeTrue();
        result.Result.SaleStartDate.Should().Be(request.SaleStartDate);
        result.Result.SaleEndDate.Should().Be(request.SaleEndDate);
    }

    private NftController Controller()
    {
        var controller = new NftController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.Avatar = Wizard();
        return controller;
    }

    private NextGenSoftware.OASIS.API.Core.Holons.Avatar Wizard() => new()
    {
        Id = _wizard, Username = "wizard", AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard)
    };

    private static NftModels.MintAndPlaceGeoSpatialNFTRequest Geo(string? mintedBy)
    {
        var request = Fill(new NftModels.MintAndPlaceGeoSpatialNFTRequest(), mintedBy);
        request.GeoNFTMetaDataProvider = "MongoDBOASIS";
        request.Lat = 51.5074;
        request.Long = -0.1278;
        return request;
    }

    private static T Fill<T>(T request, string? mintedBy) where T : NftModels.MintNFTTransactionRequest
    {
        request.MintedByAvatarId = mintedBy!;
        request.Title = "Kept";
        request.Description = "kept";
        request.Symbol = "KT";
        request.NumberToMint = 1;
        request.OnChainProvider = "HashgraphOASIS";
        request.OffChainProvider = "MongoDBOASIS";
        request.NFTOffChainMetaType = "ExternalJSONURL";
        request.NFTStandardType = "HederaHTS";
        request.JSONMetaDataURL = "https://example.invalid/metadata.json";
        request.ImageUrl = "https://example.invalid/image.png";
        request.SendToAddressAfterMinting = "recipient-wallet";
        return request;
    }

    private async Task StartAsync()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_MONGO_CONFORMANCE_URI")
            ?? throw new InvalidOperationException("OASIS_MONGO_CONFORMANCE_URI must point at a throwaway replica set.");
        new Uri(uri).Host.Should().Be("127.0.0.1", "these cases only ever write to a throwaway local server");
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                NFT = new NFTSettings(),
                Security = new SecuritySettings { RecordIdKey = "mint-route-test-key" },
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
            }
        };
        ProviderManager.Instance.OASISDNA = dna;
        ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        _provider = new MongoDBOASIS(uri, "OASISAPI_DEV") { OASISDNA = dna };
        ProviderManager.Instance.RegisterProvider(_provider);
        var active = await ProviderManager.Instance.SetAndActivateCurrentStorageProviderAsync(_provider.ProviderType.Value);
        active.IsError.Should().BeFalse(active.Message);

        OASISRequestContext.CurrentAvatarId = _wizard;
        OASISRequestContext.CurrentAvatar = Wizard();

        var chain = new Mock<IOASISNFTProvider>();
        chain.As<IOASISBlockchainStorageProvider>();
        chain.SetupAllProperties();
        chain.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.HashgraphOASIS);
        chain.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Blockchain);
        chain.Setup(x => x.IsProviderActivated).Returns(true);
        chain.Setup(x => x.MintNFTAsync(It.IsAny<IMintWeb3NFTRequest>())).ReturnsAsync(() => new OASISResult<IWeb3NFTTransactionResponse>
        {
            Result = new Web3NFTTransactionResponse
            {
                TransactionResult = "mint-" + Guid.NewGuid().ToString("N"),
                Web3NFT = new Web3NFT { NFTTokenAddress = "asset-" + Guid.NewGuid().ToString("N"), OASISMintWalletAddress = "sender", MetaData = new Dictionary<string, string>() }
            }
        });
        chain.Setup(x => x.SendNFTAsync(It.IsAny<ISendWeb3NFTRequest>()))
            .ReturnsAsync(() => new OASISResult<IWeb3NFTTransactionResponse> { Result = new Web3NFTTransactionResponse { TransactionResult = "send" } });
        ProviderManager.Instance.UnRegisterProvider(ProviderType.HashgraphOASIS);
        ProviderManager.Instance.RegisterProvider(chain.Object);
    }

    public void Dispose()
    {
        ProviderManager.Instance.UnRegisterProvider(ProviderType.HashgraphOASIS);
        ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        OASISRequestContext.CurrentAvatar = null;
        OASISRequestContext.CurrentAvatarId = null;
    }
}

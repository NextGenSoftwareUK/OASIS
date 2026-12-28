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
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>A remint counts, against the monthly limit and the per request limit, exactly the NFTs it creates.</summary>
[Collection("ProviderManagerSingleton")]
public sealed class NFTRemintCountTests
{
    // Each entry's own NumberToMint (-1 = the entry has none), and the NFTs a remint of them creates.
    public static TheoryData<bool, int[], int> Cases
    {
        get
        {
            var data = new TheoryData<bool, int[], int>();
            foreach (bool geo in new[] { false, true })
            {
                data.Add(geo, new[] { 6, -1 }, 12);
                data.Add(geo, new[] { 10, -1 }, 20);
                data.Add(geo, new[] { 5, -1 }, 10);
                data.Add(geo, new[] { -1, -1 }, 4);
                data.Add(geo, new[] { 3, 4 }, 7);
                data.Add(geo, new[] { 1, 1, 1 }, 3);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ARemintOverTheMonthlyLimitMintsNothing(bool geo, int[] counts, int created) => await WithAChain(async (world, user, ledger, chain) =>
    {
        world.Dna.OASIS.NFT.PaidPlanMaximumNumberToMint = 100;
        ledger.Limit = created - 1;

        var (error, code, message) = await Remint(world, user, geo, Seed(world, user, geo), counts);

        error.Should().BeTrue();
        code.Should().Be(MintAllowanceMonth.LimitReachedCode, message);
        ledger.Month.Used.Should().Be(0);
        ledger.Month.Reserved.Should().Be(0);
        chain.Verify(x => x.MintNFTAsync(It.IsAny<IMintWeb3NFTRequest>()), Times.Never);
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ARemintCountsAndRecordsEveryNftItCreates(bool geo, int[] counts, int created) => await WithAChain(async (world, user, ledger, chain) =>
    {
        world.Dna.OASIS.NFT.PaidPlanMaximumNumberToMint = created;
        ledger.Limit = created;
        var id = Seed(world, user, geo);

        var (error, _, message) = await Remint(world, user, geo, id, counts);

        error.Should().BeFalse(message);
        chain.Verify(x => x.MintNFTAsync(It.IsAny<IMintWeb3NFTRequest>()), Times.Exactly(created));
        ledger.Month.Used.Should().Be(created);
        ledger.Month.Reserved.Should().Be(0);
        // What the customer sees: the stored NFT lists every one that was minted.
        var record = world.Load(id);
        var json = record.MetaData[geo ? "GEONFT.WEB4GEONFT" : "NFT.WEB4NFT"].ToString()!;
        using var stored = JsonDocument.Parse(json);
        stored.RootElement.GetProperty("Web3NFTs").GetArrayLength().Should().Be(created);
        if (geo)
            stored.RootElement.GetProperty("Lat").GetDouble().Should().Be(51, "the location must survive a remint");
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ARemintOverThePerRequestLimitMintsNothing(bool geo, int[] counts, int created) => await WithAChain(async (world, user, ledger, chain) =>
    {
        world.Dna.OASIS.NFT.PaidPlanMaximumNumberToMint = created - 1;
        ledger.Limit = 100;

        var (error, code, message) = await Remint(world, user, geo, Seed(world, user, geo), counts);

        error.Should().BeTrue();
        code.Should().Be(NFTManager.MintQuantityOutOfRangeErrorCode, message);
        ledger.Month.Operations.Should().BeEmpty();
        chain.Verify(x => x.MintNFTAsync(It.IsAny<IMintWeb3NFTRequest>()), Times.Never);
    });

    private static Guid Seed(NFTTestWorld world, Guid user, bool geo)
    {
        var id = Guid.NewGuid();
        Web4NFT nft = geo ? new Web4OASISGeoSpatialNFT { Lat = 51, Long = 2, PlacedByAvatarId = user, GeoNFTMetaDataProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS) } : new Web4NFT();
        nft.Id = id;
        nft.MintedByAvatarId = user;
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

        var holon = new Holon(geo ? HolonType.Web4GeoNFT : HolonType.Web4NFT) { Id = id, Name = "Original", CreatedByAvatarId = user };
        holon.MetaData[geo ? "GEONFT.WEB4GEONFT" : "NFT.WEB4NFT"] = nft is IWeb4GeoSpatialNFT place ? JsonSerializer.Serialize(place) : JsonSerializer.Serialize((IWeb4NFT)nft);
        world.Put(holon);
        return id;
    }

    private static async Task<(bool Error, string Code, string Message)> Remint(NFTTestWorld world, Guid user, bool geo, Guid id, int[] counts)
    {
        var entries = counts.Select(count => (IMintWeb3NFTRequest)new MintWeb3NFTRequest { NumberToMint = count < 0 ? null : count }).ToList();
        if (geo)
        {
            var result = await world.NFTs(user).RemintGeoNftAsync(new RemintWeb4GeoNFTRequest
            {
                Web4GeoNFT = new Web4OASISGeoSpatialNFT { Id = id }, Web3NFTs = entries, SendToAddressAfterMinting = "buyer-wallet"
            });
            return (result.IsError, result.ErrorCode, result.Message);
        }

        var minted = await world.NFTs(user).RemintNftAsync(new RemintWeb4NFTRequest
        {
            Web4NFT = new Web4NFT { Id = id }, Web3NFTs = entries, SendToAddressAfterMinting = "buyer-wallet"
        });
        return (minted.IsError, minted.ErrorCode, minted.Message);
    }

    /// <summary>The monthly counter's own rules, held in memory.</summary>
    private sealed class InMemoryMintLedger : IMintAllowance
    {
        public readonly MintAllowanceMonth Month = new();
        public int Limit = 100;

        public Task<OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count, string idempotencyKey,
            string requestFingerprint, bool retrySafe = false)
        {
            string key = idempotencyKey ?? Guid.NewGuid().ToString("N");
            var reserved = Month.Reserve(key, requestFingerprint, count, Limit, DateTime.UtcNow);
            return Task.FromResult(reserved.IsError
                ? new OASISResult<MintReserveOutcome> { IsError = true, ErrorCode = reserved.ErrorCode, Message = reserved.Message }
                : new OASISResult<MintReserveOutcome>(new MintReserveOutcome(new MintReservation(avatarId, meter, "month", key, count), null)));
        }

        public Task<OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed, string completedResult)
            => Task.FromResult(new OASISResult<bool>(Month.Settle(reservation.OperationKey, minted, provenFailed, completedResult, DateTime.UtcNow)));

        public Task<OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter) => throw new NotSupportedException();
    }

    private static async Task WithAChain(Func<NFTTestWorld, Guid, InMemoryMintLedger, Mock<IOASISNFTProvider>, Task> test)
    {
        using var world = new NFTTestWorld();
        var user = Guid.NewGuid();
        world.SignIn(user);
        world.Dna.OASIS.NFT.PaidPlanMintChains = new[] { "HashgraphOASIS" };
        var ledger = new InMemoryMintLedger();
        NFTManager.MintAllowance = ledger;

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
            await test(world, user, ledger, provider);
        }
        finally
        {
            ProviderManager.Instance.UnRegisterProvider(ProviderType.HashgraphOASIS);
        }
    }
}

using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed class GeoNftCollectionConcurrencyTests
{
    private static (AvatarManager Manager, Mock<IOASISStorageProvider> Provider) Instance(
        ConditionalHolonStore store, params AvatarDetail[] avatars) => Instance(store, true, avatars);

    private static (AvatarManager Manager, Mock<IOASISStorageProvider> Provider) Instance(
        ConditionalHolonStore store, bool conditionalWrites, params AvatarDetail[] avatars)
        => Instance(store, conditionalWrites, HyperDriveModes.Legacy, avatars);

    private static (AvatarManager Manager, Mock<IOASISStorageProvider> Provider) Instance(
        ConditionalHolonStore store, bool conditionalWrites, string mode, params AvatarDetail[] avatars)
    {
        var provider = store.NewProvider(ProviderType.MongoDBOASIS, "geonft-collection", conditionalWrites);
        foreach (var avatar in avatars)
            provider.Setup(p => p.LoadAvatarDetailAsync(avatar.Id, 0))
                .ReturnsAsync(() => new OASISResult<IAvatarDetail>(avatar));
        provider.Setup(p => p.LoadAllAvatarDetailsAsync(0))
            .ReturnsAsync(() => new OASISResult<IEnumerable<IAvatarDetail>>(avatars));
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>()))
            .ReturnsAsync((IAvatarDetail saved) => new OASISResult<IAvatarDetail>(saved));
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = mode,
            Security = new SecuritySettings { RecordIdKey = "unit-test-record-id-key" },
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 5 } } };
        return (new AvatarManager(provider.Object, dna, new ProviderManager(null, dna)), provider);
    }

    private static IWeb4GeoSpatialNFT Nft(Guid id, int globalLimit)
    {
        var nft = new Mock<IWeb4GeoSpatialNFT>();
        nft.SetupGet(n => n.Id).Returns(id);
        nft.SetupGet(n => n.PermSpawn).Returns(false);
        nft.SetupGet(n => n.AllowOtherPlayersToAlsoCollect).Returns(true);
        nft.SetupGet(n => n.GlobalSpawnQuantity).Returns(globalLimit);
        nft.SetupGet(n => n.PlayerSpawnQuantity).Returns(10);
        return nft.Object;
    }

    private static AvatarDetail Player() => new()
        { Id = Guid.NewGuid(), Inventory = new List<IInventoryItem>(), MetaData = new Dictionary<string, object>() };

    private static InventoryItem Item(Guid nftId) => new() { GeoNFTId = nftId, Quantity = 1, Stack = true };

    [Fact]
    public async Task WithoutConditionalWritesACollectIsRefusedAndWritesNothing()
    {
        var store = new ConditionalHolonStore();
        var player = Player(); var nft = Nft(Guid.NewGuid(), 1);
        var (manager, provider) = Instance(store, false, player);

        var result = await manager.CollectGeoNFTInventoryAsync(player.Id, nft, Item(nft.Id));

        result.IsError.Should().BeTrue();
        store.Records().Should().BeEmpty();
        provider.Verify(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>()), Times.Never);
    }

    [Fact]
    public async Task TwoInstancesCannotBothCollectTheLastOne()
    {
        var store = new ConditionalHolonStore();
        var first = Player(); var second = Player(); var earlier = Player(); var nftId = Guid.NewGuid(); var nft = Nft(nftId, 2);
        var (one, _) = Instance(store, first, second, earlier);
        var (two, _) = Instance(store, first, second, earlier);
        // One of two is already collected, so the record exists and both collects decide on the same version.
        (await one.CollectGeoNFTInventoryAsync(earlier.Id, nft, Item(nftId))).IsError.Should().BeFalse();
        store.RaceTheNextReads(2);

        var results = await Task.WhenAll(
            one.CollectGeoNFTInventoryAsync(first.Id, nft, Item(nftId)),
            two.CollectGeoNFTInventoryAsync(second.Id, nft, Item(nftId)));

        results.Count(r => !r.IsError).Should().Be(1, string.Join(" | ", results.Select(r => r.Message)));
        (first.Inventory.Count + second.Inventory.Count).Should().Be(1);
        store.Conflicts.Should().Be(1);
    }

    [Fact]
    public async Task AStatusReadWritesNothingAndReadsTheRecordsTogether()
    {
        var store = new ConditionalHolonStore();
        var player = Player();
        var nfts = Enumerable.Range(0, 500).Select(_ => Nft(Guid.NewGuid(), 10)).ToArray();
        var (manager, provider) = Instance(store, player);

        var status = await manager.GetGeoNFTCollectionStatusesAsync(player.Id, nfts);

        status.IsError.Should().BeFalse(status.Message);
        status.Result!.Should().HaveCount(500).And.OnlyContain(s => s.CanCollect);
        store.Records().Should().BeEmpty();
        provider.Verify(p => p.LoadAllAvatarDetailsAsync(0), Times.Once);
        provider.Verify(p => p.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(),
            It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task AvatarDetailsAreReadOnceWhenTheRecordIsCreatedAndNeverAfter()
    {
        var store = new ConditionalHolonStore();
        var player = Player(); var nftId = Guid.NewGuid(); var nft = Nft(nftId, 10);
        var (manager, provider) = Instance(store, player);

        (await manager.CollectGeoNFTInventoryAsync(player.Id, nft, Item(nftId))).IsError.Should().BeFalse();
        (await manager.CollectGeoNFTInventoryAsync(player.Id, nft, Item(nftId))).IsError.Should().BeFalse();
        var status = await manager.GetGeoNFTCollectionStatusesAsync(player.Id, new[] { nft });

        status.Result!.Single().GlobalCollectionCount.Should().Be(2);
        player.Inventory.Single().Quantity.Should().Be(2);
        provider.Verify(p => p.LoadAllAvatarDetailsAsync(0), Times.Once);
    }

    [Theory]
    [InlineData(HyperDriveModes.Legacy)] [InlineData(HyperDriveModes.V2)]
    public async Task APlantedCountRecordIsReplacedAndCanBeWrittenAgain(string mode)
    {
        var store = new ConditionalHolonStore();
        var player = Player(); var nftId = Guid.NewGuid(); var nft = Nft(nftId, 10);
        var attacker = Guid.NewGuid();
        var planted = new Holon { Id = AvatarManager.GetGeoNFTCollectionRecordId(nftId, "unit-test-record-id-key"),
            Name = "planted", CreatedByAvatarId = attacker, IsPublic = false };
        planted.MetaData["GeoNFT.Collectors.v1"] = "{\"" + attacker + "\":{\"Count\":1000}}";
        store.Put(planted);
        var (manager, _) = Instance(store, true, mode, player);

        for (var i = 0; i < 2; i++)
        {
            var collected = await manager.CollectGeoNFTInventoryAsync(player.Id, nft, Item(nftId));
            collected.IsError.Should().BeFalse(collected.Message);
        }

        store.Records().Single().Name.Should().NotBe("planted");
        (await manager.GetGeoNFTCollectionStatusesAsync(player.Id, new[] { nft })).Result!.Single()
            .GlobalCollectionCount.Should().Be(2);
    }

    [Fact]
    public async Task WithoutTheRecordIdKeyACollectIsRefusedAndWritesNothing()
    {
        var store = new ConditionalHolonStore();
        var player = Player(); var nftId = Guid.NewGuid(); var nft = Nft(nftId, 10);
        var (manager, _) = Instance(store, player);
        manager.OASISDNA.OASIS.Security.RecordIdKey = "";

        var collected = await manager.CollectGeoNFTInventoryAsync(player.Id, nft, Item(nftId));

        collected.ErrorCode.Should().Be("RECORD_ID_KEY_MISSING");
        store.Records().Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ASaveThatLandedButReportedAnErrorGrantsTheItemOnce(bool withOperationId)
    {
        var store = new ConditionalHolonStore();
        var player = Player(); var nftId = Guid.NewGuid(); var nft = Nft(nftId, 10);
        var (manager, provider) = Instance(store, player);
        // What the store holds, detached from the objects the manager works on.
        static AvatarDetail Copy(IAvatarDetail avatar) => new()
            { Id = avatar.Id, Inventory = new List<IInventoryItem>(avatar.Inventory), MetaData = new Dictionary<string, object>(avatar.MetaData) };
        var kept = Copy(player);
        provider.Setup(p => p.LoadAvatarDetailAsync(player.Id, 0))
            .ReturnsAsync(() => new OASISResult<IAvatarDetail>(Copy(kept)));
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail saved) =>
        {
            kept = Copy(saved);
            // The store keeps dates to the millisecond.
            kept.Inventory = kept.Inventory.Select(i => (IInventoryItem)new InventoryItem
            {
                Id = i.Id, GeoNFTId = i.GeoNFTId, Quantity = i.Quantity, Stack = i.Stack,
                AcquiredOn = new DateTime(i.AcquiredOn.Ticks - i.AcquiredOn.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc)
            }).ToList();
            return new OASISResult<IAvatarDetail> { IsError = true, Message = "reply lost" };
        });

        var collected = await manager.CollectGeoNFTInventoryAsync(player.Id, nft, Item(nftId),
            operationId: withOperationId ? Guid.NewGuid() : Guid.Empty);

        collected.IsError.Should().BeFalse(collected.Message);
        kept.Inventory.Single().Quantity.Should().Be(1);
        provider.Verify(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>()), Times.Once);
    }

    [Fact]
    public async Task AnItemUsedBeforeTheLostReplyIsCheckedIsNotGrantedAgain()
    {
        var store = new ConditionalHolonStore();
        var player = Player(); var nftId = Guid.NewGuid(); var nft = Nft(nftId, 10);
        var (manager, provider) = Instance(store, player);
        static AvatarDetail Copy(IAvatarDetail avatar) => new()
            { Id = avatar.Id, Inventory = new List<IInventoryItem>(avatar.Inventory), MetaData = new Dictionary<string, object>(avatar.MetaData) };
        var kept = Copy(player);
        provider.Setup(p => p.LoadAvatarDetailAsync(player.Id, 0))
            .ReturnsAsync(() => new OASISResult<IAvatarDetail>(Copy(kept)));
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail saved) =>
        {
            kept = Copy(saved);
            kept.Inventory.Clear();
            return new OASISResult<IAvatarDetail> { IsError = true, Message = "reply lost" };
        });

        var collected = await manager.CollectGeoNFTInventoryAsync(player.Id, nft, Item(nftId), operationId: Guid.NewGuid());

        collected.IsError.Should().BeFalse(collected.Message);
        kept.Inventory.Should().BeEmpty();
        provider.Verify(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>()), Times.Once);
    }

    [Fact]
    public async Task AFailedAvatarSaveIsTriedAgainAndGrantsTheItemOnce()
    {
        var store = new ConditionalHolonStore();
        var player = Player(); var nftId = Guid.NewGuid(); var nft = Nft(nftId, 10);
        var (manager, provider) = Instance(store, player);
        provider.SetupSequence(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>()))
            .ReturnsAsync(new OASISResult<IAvatarDetail> { IsError = true, Message = "lost" })
            .ReturnsAsync(new OASISResult<IAvatarDetail>(player));

        var collected = await manager.CollectGeoNFTInventoryAsync(player.Id, nft, Item(nftId), operationId: Guid.NewGuid());

        collected.IsError.Should().BeFalse(collected.Message);
        player.Inventory.Single().Quantity.Should().Be(1);
    }
}

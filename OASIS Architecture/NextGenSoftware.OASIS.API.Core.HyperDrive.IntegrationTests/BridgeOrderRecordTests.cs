using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Database;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>Bridge orders kept as holons in a real local SQLite store, in both HyperDrive modes.</summary>
public sealed class BridgeOrderRecordTests
{
    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public Task AnOrderIsReadBackAsItWasLastRecorded(string mode) => WithOrdersAsync(mode, async (orders, _) =>
    {
        BridgeOrder order = NewOrder();
        Saved(await orders.CreateAsync(order));
        (order.WithdrawTransactionId, order.Status, order.ErrorCode, order.EndedAt) =
            ("source-tx", nameof(BridgeOrderStatus.NeedsReconciliation), BridgeErrorCodes.DestinationFailed, DateTime.UtcNow);
        Saved(await orders.UpdateAsync(order));

        OASISResult<BridgeOrder> read = await orders.GetAsync(order.OrderId, order.AvatarId);

        read.IsError.Should().BeFalse(read.Message);
        read.Result.Should().BeEquivalentTo(order);
    });

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public Task AnotherAvatarsOrderLooksLikeOneThatDoesNotExist(string mode) => WithOrdersAsync(mode, async (orders, _) =>
    {
        BridgeOrder order = NewOrder();
        Saved(await orders.CreateAsync(order));

        OASISResult<BridgeOrder> other = await orders.GetAsync(order.OrderId, Guid.NewGuid());
        OASISResult<BridgeOrder> missing = await orders.GetAsync(Guid.NewGuid(), order.AvatarId);

        other.ErrorCode.Should().Be(BridgeErrorCodes.OrderNotFound);
        other.Result.Should().BeNull();
        (missing.ErrorCode, missing.Message).Should().Be((other.ErrorCode, other.Message));
    });

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public Task AnOrderIsCreatedOnceAndOnlyItsOwnRecordIsUpdated(string mode) => WithOrdersAsync(mode, async (orders, _) =>
    {
        BridgeOrder order = NewOrder();
        (await orders.UpdateAsync(order)).ErrorCode.Should().Be(BridgeErrorCodes.OrderNotRecorded);
        Saved(await orders.CreateAsync(order));
        (await orders.CreateAsync(order)).ErrorCode.Should().Be(BridgeErrorCodes.OrderNotRecorded);

        BridgeOrder taken = NewOrder();
        taken.OrderId = order.OrderId;
        (await orders.UpdateAsync(taken)).IsError.Should().BeTrue();

        (await orders.GetAsync(order.OrderId, order.AvatarId)).Result.Should().BeEquivalentTo(order);
    });

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public Task AnOrdinarySaveCannotInventAnOrder(string mode) => WithOrdersAsync(mode, async (orders, holons) =>
    {
        BridgeOrder order = NewOrder();
        var invented = new Holon
        {
            Id = order.OrderId, Name = "invented", HolonType = HolonType.Holon,
            MetaData = new() { ["oasisEntityType"] = "bridgeOrder", ["bridgeOrderRecord"] = Newtonsoft.Json.JsonConvert.SerializeObject(order) }
        };

        (await holons.SaveHolonAsync(invented, order.AvatarId)).IsError.Should().BeTrue();

        (await orders.GetAsync(order.OrderId, order.AvatarId)).ErrorCode.Should().Be(BridgeErrorCodes.OrderNotFound);
    });

    private static BridgeOrder NewOrder() => new()
    {
        OrderId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), FromChain = "SOL", ToChain = "ETH", FromAmount = 0.123456789012345678m, ToAmount = 6m,
        FromAddress = "source-address", ToAddress = "destination-address", Status = nameof(BridgeOrderStatus.Pending), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
    };

    private static void Saved(OASISResult<bool> saved) => saved.IsError.Should().BeFalse(saved.Message);

    private static async Task WithOrdersAsync(string mode, Func<IBridgeOrderRepository, HolonManager, Task> verify)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-bridge-orders-");
        try
        {
            using var provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "orders.db")};Pooling=False");
            var activated = await provider.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = mode, StorageProviders = new StorageProviderSettings() } };
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            runtime.RegisterProvider(provider);
            runtime.SetAndActivateCurrentStorageProvider(provider).IsError.Should().BeFalse();
            var holons = new HolonManager(provider, dna, runtime);
            await verify(new HolonBridgeOrderRepository(holons), holons);
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

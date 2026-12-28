using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class InventoryCatalogueGrantTests
{
    private static string? Sent(string? name = null, Guid nft = default, string? rarity = null, decimal value = 0m, string[]? keys = null)
        => InventoryCatalogueGrant.FirstCallerField(name, null, false, null, false, null, null, nft, Guid.Empty, rarity, 0, 0f, false, false, value, null, keys);

    [Fact]
    public void OnlyQuantityAndStackAreAccepted() => Assert.Null(Sent());

    [Theory]
    [InlineData("Name")]
    [InlineData("NftId")]
    [InlineData("Rarity")]
    [InlineData("Value")]
    [InlineData("Properties")]
    public void AnyOtherFieldIsNamedAndRefused(string field)
    {
        string? named = field switch
        {
            "Name" => Sent(name: "Sword"),
            "NftId" => Sent(nft: Guid.NewGuid()),
            "Rarity" => Sent(rarity: "Legendary"),
            "Value" => Sent(value: 5m),
            _ => Sent(keys: new[] { "colour" })
        };
        Assert.Equal(field, named);
        Assert.StartsWith(InventoryCatalogueGrant.FieldsRefusedErrorCode, InventoryCatalogueGrant.FieldsRefused(field));
    }

    [Fact]
    public void TheEntryTakesEveryFieldFromTheCatalogueAndOnlyTheQuantityFromTheCaller()
    {
        var catalogue = new InventoryItem
        {
            Name = "Potion of Speed", Description = "Faster", GameSource = "ODOOM", ItemType = InventoryItemType.Potion,
            Rarity = "Rare", MaxQuantity = 9, Weight = 0.5f, IsUsable = true, IsTradeable = true, Quantity = 77,
            Properties = new Dictionary<string, object> { ["OurWorld.Value"] = "12" }
        };
        var entryId = Guid.NewGuid();

        var item = InventoryCatalogueGrant.Derive(catalogue, entryId, 4, false, out var code, out var error);

        Assert.Null(code); Assert.Null(error);
        Assert.NotNull(item);
        Assert.Equal(entryId, item!.Id);
        Assert.Equal(4, item.Quantity);
        Assert.False(item.Stack);
        Assert.Equal("Potion of Speed", item.Name);
        Assert.Equal("Rare", item.Rarity);
        Assert.Equal("12", item.Properties["OurWorld.Value"]);
        Assert.NotSame(catalogue.Properties, item.Properties);
    }

    [Fact]
    public void AMissingCatalogueItemIsRefusedWithItsOwnCode()
    {
        Assert.Null(InventoryCatalogueGrant.Derive(null, Guid.NewGuid(), 1, true, out var code, out _));
        Assert.Equal(InventoryCatalogueGrant.NotFoundErrorCode, code);
    }

    [Fact]
    public void AnNftBackedCatalogueItemIsNeverGrantedByAClient()
    {
        Assert.Null(InventoryCatalogueGrant.Derive(new InventoryItem { Name = "x", NftId = Guid.NewGuid() }, Guid.NewGuid(), 1, true, out var code, out _));
        Assert.Equal(InventoryCatalogueGrant.NftBackedErrorCode, code);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1001)]
    public void TheQuantityIsCapped(int quantity)
    {
        Assert.Null(InventoryCatalogueGrant.Derive(new InventoryItem { Name = "x" }, Guid.NewGuid(), quantity, true, out var code, out _));
        Assert.Equal(InventoryClientGrantPolicy.ErrorCode, code);
    }

    [Fact]
    public async Task AHostedCatalogueGrantWithItsOwnFieldsIsRejectedBeforeProviderAccess()
    {
        var provider = new Mock<IOASISStorageProvider>();
        var dna = new OASISDNA { OASIS = { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy } };
        dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        var command = new HostedSyncCommandItem
        {
            OperationId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(),
            EntityType = HyperDriveEntityTypes.InventoryItem,
            PayloadJson = HyperDriveJson.Serialize(new HyperDriveInventoryGrantCommand
            {
                CatalogueItemId = Guid.NewGuid(), Quantity = 1, Name = "Sword", Value = 1000m
            })
        };

        var outcome = await new HyperDriveCommandExecutor(provider.Object, dna).ExecuteAsync(command, default);

        Assert.False(outcome.Succeeded);
        Assert.Equal(InventoryCatalogueGrant.FieldsRefusedErrorCode, outcome.Code);
        Assert.Empty(provider.Invocations);
    }
}

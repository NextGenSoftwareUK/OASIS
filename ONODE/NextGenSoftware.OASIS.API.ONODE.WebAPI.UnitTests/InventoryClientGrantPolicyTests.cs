using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class InventoryClientGrantPolicyTests
{
    [Fact]
    public void APlainGrantIsAccepted()
        => Assert.Null(InventoryClientGrantPolicy.Check(Guid.Empty, Guid.Empty, null, 0m, 3, new[] { "colour" }));

    [Theory]
    [InlineData("nft")]
    [InlineData("geonft")]
    [InlineData("rarity")]
    [InlineData("value")]
    [InlineData("valueproperty")]
    [InlineData("quantity")]
    public void AForgedFieldIsRefusedWithAClearCode(string field)
    {
        string? message = field switch
        {
            "nft" => InventoryClientGrantPolicy.Check(Guid.NewGuid(), Guid.Empty, null, 0m, 1),
            "geonft" => InventoryClientGrantPolicy.Check(Guid.Empty, Guid.NewGuid(), null, 0m, 1),
            "rarity" => InventoryClientGrantPolicy.Check(Guid.Empty, Guid.Empty, "Legendary", 0m, 1),
            "value" => InventoryClientGrantPolicy.Check(Guid.Empty, Guid.Empty, null, 9m, 1),
            "valueproperty" => InventoryClientGrantPolicy.Check(Guid.Empty, Guid.Empty, null, 0m, 1, new[] { "OurWorld.Value" }),
            _ => InventoryClientGrantPolicy.Check(Guid.Empty, Guid.Empty, null, 0m, InventoryClientGrantPolicy.MaxQuantity + 1)
        };
        Assert.NotNull(message);
        Assert.StartsWith(InventoryClientGrantPolicy.ErrorCode, message);
    }

    [Fact]
    public async Task AHostedInventoryCommandWithAForgedGeoNftIsRejectedBeforeProviderAccess()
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
                Name = "Sword", Quantity = 1, GeoNftId = Guid.NewGuid(), Value = 1000m
            })
        };

        var outcome = await new HyperDriveCommandExecutor(provider.Object, dna).ExecuteAsync(command, default);

        Assert.False(outcome.Succeeded);
        Assert.Equal(InventoryClientGrantPolicy.ErrorCode, outcome.Code);
        Assert.Empty(provider.Invocations);
    }
}

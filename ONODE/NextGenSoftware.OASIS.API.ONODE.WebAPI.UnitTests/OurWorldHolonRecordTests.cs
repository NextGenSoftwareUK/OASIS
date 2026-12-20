using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class OurWorldHolonRecordTests
{
    [Fact]
    public void AnOrderSurvivesTheMetadataRoundTripIncludingDecimalsListsDatesAndNulls()
    {
        var order = new OLandOrder
        {
            Id = Guid.NewGuid().ToString("D"), AvatarId = "a", ParcelIds = new List<string> { "x", "y" }, AmountMinorUsd = 12345678901L, AreaSquareMetres = 2.5,
            CreatedUtc = new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc), NativeUsdPrice = 0.123456789012345678m, NativePricePublishedUtc = null, NativeDecimals = 9
        };
        var holon = new Holon { Id = Guid.NewGuid() };
        holon.WriteFrom(order);
        Assert.False(holon.MetaData.ContainsKey(nameof(OLandOrder.NativePricePublishedUtc)));
        Assert.IsType<string>(holon.MetaData[nameof(OLandOrder.NativeUsdPrice)]);
        var read = holon.ReadAs<OLandOrder>();
        Assert.Equal(order.ParcelIds, read.ParcelIds); Assert.Equal(order.AmountMinorUsd, read.AmountMinorUsd);
        Assert.Equal(order.NativeUsdPrice, read.NativeUsdPrice); Assert.Equal(order.CreatedUtc, read.CreatedUtc); Assert.Equal(DateTimeKind.Utc, read.CreatedUtc.Kind);
        Assert.Null(read.NativePricePublishedUtc); Assert.Equal("quoted", read.State);
        // Clearing a value removes its key, so a cleared unique key is released.
        read.ActiveAvatar = null; order.ActiveAvatar = "a"; holon.WriteFrom(order); Assert.Equal("a", holon.Str(nameof(OLandOrder.ActiveAvatar)));
        order.ActiveAvatar = null; holon.WriteFrom(order); Assert.Null(holon.Str(nameof(OLandOrder.ActiveAvatar)));
    }

    [Fact]
    public void TypedReadsAcceptWhateverNumericWidthAStoreReturns()
    {
        var holon = new Holon { MetaData = new Dictionary<string, object> { ["i"] = 5L, ["d"] = 3, ["b"] = true, ["t"] = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), ["s"] = "x" } };
        Assert.Equal(5, holon.Int("i")); Assert.Equal(3d, holon.Dbl("d")); Assert.True(holon.Bool("b")); Assert.Equal("x", holon.Str("s"));
        Assert.Equal(DateTimeKind.Utc, holon.Utc("t").Kind); Assert.Equal(0, holon.Int("missing")); Assert.False(holon.Bool("missing")); Assert.Null(holon.Str("missing"));
    }

    [Fact]
    public void NaturalKeysGiveStableDistinctIdentities()
    {
        Assert.Equal(OurWorldHolonStore.IdFor("garden.gardener", "a"), OurWorldHolonStore.IdFor("garden.gardener", "a"));
        Assert.NotEqual(OurWorldHolonStore.IdFor("garden.gardener", "a"), OurWorldHolonStore.IdFor("garden.care", "a"));
        Assert.NotEqual(OurWorldHolonStore.IdFor("garden.gardener", "a"), OurWorldHolonStore.IdFor("garden.gardener", "b"));
        Assert.NotEqual(Guid.Empty, OurWorldHolonStore.IdFor("k", ""));
    }
}

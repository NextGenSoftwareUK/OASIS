using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.IntegrationTests;
using NextGenSoftware.OASIS.API.Native.EndPoint;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.IntegrationTests;

/// <summary>The end point's managers over the shipping LocalFile provider. Signed: Tess (Claude).</summary>
public sealed class BootedEndPointTests
{
    [Fact]
    public async Task HolonsSavedThroughTheEndPointAreStored()
    {
        using var rig = await LocalFileRig.StartAsync();
        Boot.OASISDNA = rig.Dna;
        var api = new OASISAPI { IsOASISBooted = true };
        var holon = new Holon { Name = "from the native end point" };

        var saved = await api.Data.SaveHolonAsync(holon, Guid.NewGuid());
        Assert.False(saved.IsError, saved.Message);
        var loaded = await api.Data.LoadHolonAsync(saved.Result.Id);

        Assert.Equal("from the native end point", loaded.Result.Name);
        Assert.Same(api.Data, api.Data);
    }
}

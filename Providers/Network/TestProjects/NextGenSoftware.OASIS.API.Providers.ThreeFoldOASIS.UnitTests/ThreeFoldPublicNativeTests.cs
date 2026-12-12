using System.Text.Json;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS.UnitTests;

public sealed class ThreeFoldPublicNativeTests
{
    [Fact]
    [Trait("Category", "NativeThreeFoldPublic")]
    public async Task RetainedNativeCatalogueRunsSharedManagerThreeAndTwo()
    {
        string? path = Environment.GetEnvironmentVariable("COSMIC_THREEFOLD_PUBLIC_SOURCE");
        if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("Explicit retained catalogue required.");
        string json = await File.ReadAllTextAsync(path!);
        using var source = ThreeFoldPublicNodeMetadataSource.FromJson(json);
        using var configuration = JsonDocument.Parse(json);
        var keys = configuration.RootElement.GetProperty("nodeIds").EnumerateArray().Select(row => row.GetString()!).ToArray();
        Assert.False((await source.ActivateQuerySourceAsync(default)).IsError);
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2 } };
        var manager = new HolonManager(null, dna, new ProviderManager(null, dna));
        using var output = new StringWriter();
        var actor = Guid.NewGuid();
        var full = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, keys, actor, output);
        var subset = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, keys.Take(2), actor, output);
        Assert.Equal(3, full.Count);
        Assert.Equal(2, subset.Count);
    }
}

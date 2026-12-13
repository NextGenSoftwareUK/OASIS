using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.UnitTests;

public sealed class ChainLinkPublicFeedNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [Fact]
    [Trait("Category", "RequiresSetting")]
    public async Task RetainedNativeCatalogueRunsSharedManagerThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_CHAINLINK_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        string json = await File.ReadAllTextAsync(path);
        using var source = ChainLinkPublicFeedMetadataSource.FromJson(json);
        using var configuration = JsonDocument.Parse(json);
        var keys = configuration.RootElement.GetProperty("feeds").EnumerateArray().Select(row => row.GetProperty("address").GetString()!).ToArray();
        var activation = await source.ActivateQuerySourceAsync(default);
        Assert.False(activation.IsError, activation.Exception?.ToString());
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

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS.UnitTests;

[TestClass]
public sealed class BlockscoutPublicAddressNativeTests
{
    // Opt-in native/fixture test: needs its explicit env/catalogue; fails loudly (not skipped) without it; excluded by the shard default filter.
    [TestMethod]
    [TestCategory("NativeEngineFixture")]
    [TestCategory("NativeBlockscoutPublic")]
    public async Task RetainedNativeCatalogueRunsSharedManagerThreeAndTwo()
    {
        string? path = Environment.GetEnvironmentVariable("COSMIC_BLOCKSCOUT_PUBLIC_SOURCE");
        if (string.IsNullOrEmpty(path)) Assert.Fail("Explicit retained catalogue required.");
        string json = await File.ReadAllTextAsync(path!);
        using var source = BlockscoutOASIS.FromPublicQueryConfiguration(json);
        using var configuration = JsonDocument.Parse(json);
        var keys = configuration.RootElement.GetProperty("addresses").EnumerateArray().Select(row => row.GetString()!).ToArray();
        Assert.IsFalse((await source.ActivateQuerySourceAsync(default)).IsError);
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2 } };
        var manager = new HolonManager(null, dna, new ProviderManager(null, dna));
        using var output = new StringWriter();
        var actor = Guid.NewGuid();
        var full = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, keys, actor, output);
        var subset = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, keys.Take(2), actor, output);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

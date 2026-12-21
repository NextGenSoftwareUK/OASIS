using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.CqlTests;

[TestClass]
public sealed class RootstockStoryLensPublicAccountMetadataTests
{
    // Each retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    private static async Task RunAsync<T>(string variable, Func<string, T> create) where T : class, ICosmicQueryStorageProvider, IDisposable
    {
        string path = Environment.GetEnvironmentVariable(variable) ?? throw new InvalidOperationException(variable + " is required.");
        string json = await File.ReadAllTextAsync(path);
        using var configuration = JsonDocument.Parse(json);
        var keys = configuration.RootElement.GetProperty("addresses").EnumerateArray().Select(row => row.GetString()!).ToArray();
        var source = create(json);
        try
        {
            dynamic activation = await ((dynamic)source).ActivateQuerySourceAsync(default(CancellationToken));
            Assert.IsFalse((bool)activation.IsError, (string)(activation.Message ?? "activation failed"));
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2 } };
            var manager = new HolonManager(null, dna, new ProviderManager(null, dna));
            using var output = new StringWriter();
            var actor = Guid.NewGuid();
            var full = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, keys, actor, output);
            var subset = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, keys.Take(2), actor, output);
            Assert.AreEqual(3, full.Count);
            Assert.AreEqual(2, subset.Count);
        }
        finally { source.Dispose(); }
    }

    [TestMethod, TestCategory("RootstockPublicAccountsNative")]
    public Task RootstockReturnsThreeAndTwo() => RunAsync("OASIS_ROOTSTOCK_PUBLIC_SOURCE", json => RootstockOASIS.RootstockPublicAccountMetadataSource.FromJson(json));

    [TestMethod, TestCategory("StoryPublicAccountsNative")]
    public Task StoryReturnsThreeAndTwo() => RunAsync("OASIS_STORY_PUBLIC_SOURCE", json => StoryProtocolOASIS.StoryPublicAccountMetadataSource.FromJson(json));

    [TestMethod, TestCategory("LensPublicAccountsNative")]
    public Task LensReturnsThreeAndTwo() => RunAsync("OASIS_LENS_PUBLIC_SOURCE", json => LensOASIS.LensPublicAccountMetadataSource.FromJson(json));

    [TestMethod, TestCategory("RoninPublicAccountsNative")]
    public Task RoninReturnsThreeAndTwo() => RunAsync("OASIS_RONIN_PUBLIC_SOURCE", json => RoninOASIS.RoninPublicAccountMetadataSource.FromJson(json));

    [TestMethod, TestCategory("ImmutableZkEVMPublicAccountsNative")]
    public Task ImmutableZkEVMReturnsThreeAndTwo() => RunAsync("OASIS_IMMUTABLEZKEVM_PUBLIC_SOURCE", json => ImmutableZkEVMOASIS.ImmutableZkEVMPublicAccountMetadataSource.FromJson(json));
}

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CosmicCqlDemo;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.SynapseOASIS.UnitTests;

[TestClass]
public sealed class SynapsePublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod, TestCategory("NativeSynapsePublic")]
    public async Task RetainedNativeCatalogueRunsSharedManagerThreeAndTwo()
    {
        var path = Environment.GetEnvironmentVariable("COSMIC_SYNAPSE_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        var json = await File.ReadAllTextAsync(path);
        using var document = JsonDocument.Parse(json);
        var keys = document.RootElement.GetProperty("messageIds").EnumerateArray().Select(value => value.GetString()!).ToArray();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var source = SynapsePublicTransactionMetadataSource.FromJson(json);
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Message + " " + activation.Exception);
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2 } };
        var manager = new HolonManager(null, dna, new ProviderManager(null, dna));
        var actor = Guid.NewGuid();
        var full = await NativeKeySetWalkthrough.RunAsync(manager, source, keys, actor, Console.Out, deadline.Token);
        var subset = await NativeKeySetWalkthrough.RunAsync(manager, source, keys.Take(2), actor, Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

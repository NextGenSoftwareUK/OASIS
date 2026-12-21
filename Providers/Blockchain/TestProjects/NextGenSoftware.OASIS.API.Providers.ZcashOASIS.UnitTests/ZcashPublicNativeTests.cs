using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ZcashOASIS.UnitTests;

[TestClass]
public sealed class ZcashPublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod, TestCategory("NativeZcashPublic")]
    public async Task LivePublicBlockSummariesReturnThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_ZCASH_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        var configuration = await File.ReadAllTextAsync(path);
        using var document = JsonDocument.Parse(configuration);
        var hashes = document.RootElement.GetProperty("blocks").EnumerateArray()
            .Select(block => block.GetProperty("hash").GetString()!).ToArray();
        using var source = ZcashPublicBlockMetadataSource.FromJson(configuration);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Message + " " + activation.Exception);
        var dna = new NextGenSoftware.OASIS.API.DNA.OASISDNA {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.V2 } };
        var manager = new NextGenSoftware.OASIS.API.Core.Managers.HolonManager(null, dna,
            new NextGenSoftware.OASIS.API.Core.Managers.ProviderManager(null, dna));
        var actor = Guid.NewGuid();
        var full = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, hashes, actor, Console.Out, deadline.Token);
        var subset = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, hashes.Take(2), actor, Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

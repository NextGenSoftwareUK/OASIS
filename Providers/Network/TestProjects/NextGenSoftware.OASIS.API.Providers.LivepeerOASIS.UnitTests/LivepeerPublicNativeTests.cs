using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.LivepeerOASIS.UnitTests;

[TestClass]
public sealed class LivepeerPublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("NativeLivepeerPublic")]
    [TestCategory("RequiresSetting")]
    public async Task RetainedNativeCatalogueRunsIdentityLookupThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_LIVEPEER_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
        var ids = new[] { "0x525419ff5707190389bfb5c87c375d710f5fcb0e", "0xac2e50c8f7ac0f82923a7df9d9903f6ec4741919", "0x4f4758f7167b18e1f5b3c1a7575e3eb584894dbc" }.Select(key => LivepeerOrchestratorQuerySource.LogicalId(owner, key)).ToArray();
        using var source = LivepeerOrchestratorQuerySource.ForReviewedTeachingCatalogue(owner);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Message + " " + activation.Exception);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, ProviderType.LivepeerOASIS, owner, ids, Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

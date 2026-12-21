using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.SelfProtocolOASIS.UnitTests;

[TestClass]
public sealed class SelfProtocolPublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("NativeSelfProtocolPublic")]
    public async Task RetainedNativeCatalogueRunsIdentityLookupThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_SELFPROTOCOL_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
        var ids = new[] { 1, 3, 4 }.Select(key => SelfProtocolRegistryQuerySource.LogicalId(owner, key)).ToArray();
        using var source = SelfProtocolRegistryQuerySource.ForReviewedTeachingCatalogue(owner);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Message + " " + activation.Exception);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, ProviderType.SelfProtocolOASIS, owner, ids, Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

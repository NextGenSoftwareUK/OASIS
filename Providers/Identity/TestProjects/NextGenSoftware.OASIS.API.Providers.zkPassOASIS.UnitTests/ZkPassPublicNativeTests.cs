using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.zkPassOASIS.UnitTests;

[TestClass]
public sealed class ZkPassPublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("NativezkPassPublic")]
    public async Task RetainedNativeCatalogueRunsIdentityLookupThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_ZKPASS_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        using var source = new ZkPassPublicAttestationQuerySource(owner, ids,
            Environment.GetEnvironmentVariable("OASIS_BLOCKSCOUT_API_KEY")
                ?? throw new InvalidOperationException("NOT RUN: set OASIS_BLOCKSCOUT_API_KEY."));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Message + " " + activation.Exception);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, ProviderType.zkPassOASIS, owner, ids, Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

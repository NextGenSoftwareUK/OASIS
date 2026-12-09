using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.FarcasterOASIS.UnitTests;

[TestClass]
public sealed class FarcasterPublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod, TestCategory("NativeFarcasterPublic")]
    [TestCategory("RequiresSetting")]
    public async Task LivePublicRecordsRunIdentityLookupThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_FARCASTER_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
        var keys = new[] { "2", "3", "5650" };
        using var source = new FarcasterPublicProfileSource(owner, keys);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Message + " " + activation.Exception);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, PType.FarcasterOASIS, owner,
            keys.Select(source.LogicalId).ToArray(), Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

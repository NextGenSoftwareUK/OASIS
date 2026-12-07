using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.ProofOfHumanityOASIS.UnitTests;

[TestClass]
public sealed class ProofOfHumanityPublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("NativeProofOfHumanityPublic")]
    public async Task RetainedNativeCatalogueRunsIdentityLookupThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_PROOFOFHUMANITY_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
        var addresses = new[] { "0xd8da6bf26964af9d7eed9e03e53415d37aa96045", "0xab5801a7d398351b8be11c439e05c5b3259aec9b", "0x220866b1a2219f40e72f5c628b65d54268ca3a9d" };
        var ids = addresses.Select(address => ProofOfHumanityRegistryQuerySource.LogicalId(owner, address)).ToArray();
        using var source = new ProofOfHumanityRegistryQuerySource(owner, addresses, addresses[0]);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Message + " " + activation.Exception);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, ProviderType.ProofOfHumanityOASIS, owner, ids, Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

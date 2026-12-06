using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS.UnitTests;

[TestClass]
public sealed class SignProtocolPublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("NativeSignProtocolPublic")]
    public async Task RetainedNativeCatalogueRunsIdentityLookupThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_SIGNPROTOCOL_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        string json = await File.ReadAllTextAsync(path);
        using var document = JsonDocument.Parse(json);
        var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
        var ids = document.RootElement.GetProperty("uids").EnumerateArray().Select(row => row.GetString()!)
            .Select(key => NativeRecordHolonMapper.StableHolonId(owner, ProviderType.SignProtocolOASIS, "sign-base-attestation-metadata", key))
            .ToArray();
        using var source = SignAttestationQuerySource.FromJson(json);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Exception?.ToString());
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, ProviderType.SignProtocolOASIS, owner, ids, Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

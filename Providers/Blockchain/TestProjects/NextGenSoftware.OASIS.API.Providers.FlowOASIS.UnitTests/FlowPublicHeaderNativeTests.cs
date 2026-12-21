using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS.UnitTests;

[TestClass]
public sealed class FlowPublicHeaderNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("NativeFlowPublic")]
    [TestCategory("RequiresSetting")]
    public async Task RetainedNativeCatalogueRunsIdentityLookupThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_FLOW_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        string json = await File.ReadAllTextAsync(path);
        using var document = JsonDocument.Parse(json);
        var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
        var ids = document.RootElement.GetProperty("blocks").EnumerateArray()
            .Select(row => NativeRecordHolonMapper.StableHolonId(owner, ProviderType.FlowOASIS, "flow-mainnet-sealed-headers", row.GetProperty("id").GetString()!))
            .ToArray();
        using var source = FlowSealedHeaderQuerySource.FromJson(json);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Exception?.ToString());
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, ProviderType.FlowOASIS, owner, ids, Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}

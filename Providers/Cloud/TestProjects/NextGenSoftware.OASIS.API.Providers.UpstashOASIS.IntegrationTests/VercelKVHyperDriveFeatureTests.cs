using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS.IntegrationTests;

/// <summary>
/// HyperDrive auto replication, load balancing and failover for VercelKVOASIS through its shipping Upstash REST client, against
/// an Upstash-compatible REST proxy over a real Redis (127.0.0.1:18079). Reported as mode "compatible": not Vercel KV itself.
/// </summary>
[TestClass, DoNotParallelize]
public class VercelKVHyperDriveFeatureTests
{
    [TestMethod, TestCategory("HyperDriveFeatures")]
    public async Task VercelKVOverUpstashRestProtocol()
    {
        if (Environment.GetEnvironmentVariable("OASIS_UPSTASH_STORAGE_CONFORMANCE") != "1")
            Assert.Inconclusive("Explicit Upstash-compatible proxy opt-in required.");
        var url = Environment.GetEnvironmentVariable("OASIS_UPSTASH_CONFORMANCE_URL");
        var token = Environment.GetEnvironmentVariable("OASIS_UPSTASH_CONFORMANCE_TOKEN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(token), "Proxy URL and token are required.");
        using var provider = new global::NextGenSoftware.OASIS.API.Providers.VercelKVOASIS.VercelKVOASIS(url!, token!);
        var report = await HyperDriveFeatureConformance.RunAsync(provider, ProviderType.VercelKVOASIS, "compatible");
        Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}");
    }
}

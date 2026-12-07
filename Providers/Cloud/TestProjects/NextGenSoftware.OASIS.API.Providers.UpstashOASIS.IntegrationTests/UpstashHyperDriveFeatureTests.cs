using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS.IntegrationTests;

/// <summary>
/// HyperDrive auto replication, load balancing and failover for UpstashOASIS through its shipping REST client, against a
/// hosted Upstash test database: the open-source REST proxy omits the upstash-sync-token the provider requires on writes.
/// </summary>
[TestClass, DoNotParallelize]
public class UpstashHyperDriveFeatureTests
{
    [TestMethod, TestCategory("HyperDriveFeatures")]
    public async Task HostedUpstash()
    {
        var url = Environment.GetEnvironmentVariable("UPSTASH_CI_REST_URL");
        var token = Environment.GetEnvironmentVariable("UPSTASH_CI_REST_TOKEN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(token), "UPSTASH_CI_REST_URL and UPSTASH_CI_REST_TOKEN of an empty test database are required.");
        using var provider = new global::NextGenSoftware.OASIS.API.Providers.UpstashOASIS.UpstashOASIS(url!, token!);
        var report = await HyperDriveFeatureConformance.RunAsync(provider, ProviderType.UpstashOASIS, "hosted");
        Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}");
    }
}

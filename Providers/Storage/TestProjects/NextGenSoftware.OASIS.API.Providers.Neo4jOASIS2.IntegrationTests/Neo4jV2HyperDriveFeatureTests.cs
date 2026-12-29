using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS2.IntegrationTests;

/// <summary>
/// HyperDrive auto replication, load balancing and failover through the Neo4jOASIS2 entry point against a dedicated Neo4j.
/// HyperDrive routes it under ProviderType.Neo4jOASIS (it is a sealed subclass); the matrix row is reported as Neo4jOASIS2.
/// </summary>
[TestClass, DoNotParallelize]
public class Neo4jV2HyperDriveFeatureTests
{
    [TestMethod, TestCategory("HyperDriveFeatures")]
    public async Task V2EntryPointProvesTheThreeFeatures()
    {
        if (Environment.GetEnvironmentVariable("OASIS_NEO4J_V2_CONFORMANCE") != "1")
            Assert.Fail("Not run: Enable only for a dedicated Neo4j test endpoint.");
        var endpoint = Environment.GetEnvironmentVariable("OASIS_NEO4J_V2_URI");
        var username = Environment.GetEnvironmentVariable("OASIS_NEO4J_V2_USERNAME");
        var password = Environment.GetEnvironmentVariable("OASIS_NEO4J_V2_PASSWORD");
        Assert.IsFalse(string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password));
        var provider = new global::NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS2(endpoint!, username!, password!);
        try
        {
            var report = await HyperDriveFeatureConformance.RunAsync(provider, ProviderType.Neo4jOASIS, "native", reportAs: "Neo4jOASIS2");
            Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}");
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}

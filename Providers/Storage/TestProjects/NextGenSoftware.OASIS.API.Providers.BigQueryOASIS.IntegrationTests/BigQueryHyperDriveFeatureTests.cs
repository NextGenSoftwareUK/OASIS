using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.BigQueryOASIS.IntegrationTests;

/// <summary>
/// HyperDrive auto replication, load balancing and failover for BigQueryOASIS through the shipping Google client against the
/// BigQuery emulator (BIGQUERY_EMULATOR_HOST). Reported as mode "compatible": the BigQuery API on an emulator, not Google's service.
/// </summary>
[TestClass, DoNotParallelize]
public class BigQueryHyperDriveFeatureTests
{
    [TestMethod, TestCategory("HyperDriveFeatures")]
    public async Task BigQueryOnTheEmulatorProvesTheThreeFeatures()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BIGQUERY_EMULATOR_HOST")))
            Assert.Inconclusive("Runs only against a local BigQuery emulator.");
        var provider = new BigQueryOASIS("demo", "oasis_hyperdrive");
        try
        {
            var report = await HyperDriveFeatureConformance.RunAsync(provider, ProviderType.BigQueryOASIS, "compatible");
            Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}");
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}

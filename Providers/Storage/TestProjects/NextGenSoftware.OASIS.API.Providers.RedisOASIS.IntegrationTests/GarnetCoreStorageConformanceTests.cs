using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = NextGenSoftware.OASIS.API.Providers.GarnetOASIS.GarnetOASIS;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class GarnetCoreStorageConformanceTests
{
    [DataTestMethod, DataRow(false), DataRow(true)]
    public async Task SharedStorageAgainstGarnet(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_GARNET_CI_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixture))
        {
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
                Assert.Fail("Native Garnet CI fixture is required; no skipped native acceptance.");
            Assert.Fail("Not run: Requires the disposable native Garnet CI fixture.");
        }

        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var path = Path.GetFullPath(fixture!);
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(path));
        StringAssert.StartsWith(Path.GetFileName(path), "oasis-garnet.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Provider.StorageKeyEnvironmentVariable)));

        var reportPath = Path.Combine(path, synchronous ? "sync.json" : "async.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));
        using var provider = new Provider("127.0.0.1:19682,abortConnect=true,connectRetry=0");
        Assert.AreEqual("GarnetOASIS", provider.ProviderName);
        var result = await CoreStorageConformance.RunAsync(provider, provider.ProviderName, "native", synchronous,
            async checkpoint =>
            {
                await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(checkpoint));
                File.Move(reportPath + ".next", reportPath, overwrite: true);
            },
            (id, sync) => sync ? Task.FromResult(provider.DeleteHolonSoft(id, false)) : provider.DeleteHolonSoftAsync(id, false),
            expectedDefaultDeletion: "soft");

        Assert.IsTrue(result.Succeeded, $"{result.CurrentCase}: {result.FailureType} {result.FailureContract}");
        Assert.IsTrue(result.FixtureCleanupComplete);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, result.Passed.Count);
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native", async id => { var purged = await provider.DeleteHolonSoftAsync(id, false); if (purged.IsError || !purged.Result) System.Console.WriteLine($"HYPERDRIVE_CLEANUP|purge {id}|{purged.Message}"); });
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

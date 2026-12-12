using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = NextGenSoftware.OASIS.API.Providers.DragonflyOASIS.DragonflyOASIS;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class DragonflyCoreStorageConformanceTests
{
    [DataTestMethod, DataRow(false), DataRow(true)]
    public async Task SharedStorageAgainstDragonfly(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_DRAGONFLY_CI_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixture))
            Assert.Inconclusive("Requires the disposable native Dragonfly CI fixture.");

        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var path = Path.GetFullPath(fixture!);
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(path));
        StringAssert.StartsWith(Path.GetFileName(path), "oasis-dragonfly.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Provider.StorageKeyEnvironmentVariable)));

        var reportPath = Path.Combine(path, synchronous ? "sync.json" : "async.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));
        using var provider = new Provider("127.0.0.1:19681,abortConnect=true,connectRetry=0");
        Assert.AreEqual("DragonflyOASIS", provider.ProviderName);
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

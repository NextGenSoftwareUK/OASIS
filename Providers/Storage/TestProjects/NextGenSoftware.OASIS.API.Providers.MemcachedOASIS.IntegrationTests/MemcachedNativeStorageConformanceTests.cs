using System.Text.Json;
using Enyim.Caching;
using Enyim.Caching.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;


namespace NextGenSoftware.OASIS.API.Providers.MemcachedOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public sealed class MemcachedNativeStorageConformanceTests
{
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CoreStorageSuiteAgainstMemcached(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_MEMCACHED_CI_FIXTURE");
        if (string.IsNullOrEmpty(fixture))
            Assert.Inconclusive("Requires the disposable Memcached CI fixture.");
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var directory = Path.GetFullPath(fixture!);
        StringAssert.StartsWith(Path.GetFileName(directory), "oasis-memcached.");
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(directory));
        var database = synchronous ? "oasis_storage_sync" : "oasis_storage_async";
        var port = synchronous ? 11232 : 11231;
        var provider = new MemcachedOASIS("127.0.0.1", port);
        var reportPath = Path.Combine(directory, $"{database}.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));

        var report = await CoreStorageConformance.RunAsync(provider, nameof(MemcachedOASIS), "native", synchronous,
            async checkpoint =>
            {
                await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(checkpoint));
                File.Move(reportPath + ".next", reportPath, overwrite: true);
            }, expectedDefaultDeletion: "absent");
        Assert.IsTrue(report.Succeeded,
            $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}; {report.Passed.Count} checks passed.");
        Assert.IsTrue(report.FixtureCleanupComplete);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, report.Passed.Count);

        var logger = Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance;
        var configuration = new MemcachedClientConfiguration(logger, new MemcachedClientOptions
        {
            Servers = new List<Server> { new() { Address = "127.0.0.1", Port = port } }
        });
        using var client = new MemcachedClient(logger, configuration);
        var holonIds = new[] { report.RootId, report.ChildId, report.ImportId }.Concat(report.BatchIds);
        foreach (var id in holonIds)
        {
            var key = $"holon:{id}";
            Assert.IsTrue((await client.GetAsync<string>(key)).Success, "Expected the exact owned soft-deleted record.");
            Assert.IsTrue(await client.RemoveAsync(key), "The daemon must acknowledge exact fixture removal.");
            var absent = await client.GetAsync<string>(key);
            Assert.IsFalse(absent.Success);
            Assert.AreEqual(1, (int)absent.StatusCode);
            Assert.IsNull(absent.Exception);
        }
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Raven.Client.Documents;
using Raven.Client.Documents.Operations;
using Raven.Client.ServerWide;
using Raven.Client.ServerWide.Operations;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class RavenNativeStorageConformanceTests
{
    private sealed class StoredHolon
    {
        public bool IsDeleted { get; set; }
    }

    [TestMethod]
    public async Task CoreStorageSuiteAgainstRavenUsesNativeDatabaseIdentity()
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_RAVEN_CI_FIXTURE");
        Assert.IsFalse(string.IsNullOrEmpty(fixture), "Requires the disposable RavenDB CI fixture.");
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var directory = Path.GetFullPath(fixture!);
        StringAssert.StartsWith(Path.GetFileName(directory), "oasis-raven.");
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(directory));

        var urls = new[] { "http://127.0.0.1:18003" };
        const string database = "oasis_bound_identity";
        using var store = new DocumentStore { Urls = urls, Database = database }.Initialize();
        await store.Maintenance.Server.SendAsync(new CreateDatabaseOperation(new DatabaseRecord(database)));
        var native = await store.Maintenance.SendAsync(new GetStatisticsOperation());
        var provider = new RavenDBOASIS(urls, database);
        try
        {
            var beforeActivation = await provider.CaptureStorageIdentityAsync();
            Assert.AreEqual("COSMIC_STORAGE_IDENTITY_NOT_READY", beforeActivation.ErrorCode);
            Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
            var first = await provider.CaptureStorageIdentityAsync();
            var second = await provider.CaptureStorageIdentityAsync();
            Assert.IsFalse(first.IsError, first.Message);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual(first.Result!.BindingFingerprint, second.Result!.BindingFingerprint);
            Assert.AreEqual(native.DatabaseId, first.Result.StoreId);
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CoreStorageSuiteAgainstRaven(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_RAVEN_CI_FIXTURE");
        if (string.IsNullOrEmpty(fixture))
            Assert.Inconclusive("Requires the disposable RavenDB CI fixture.");
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var directory = Path.GetFullPath(fixture!);
        StringAssert.StartsWith(Path.GetFileName(directory), "oasis-raven.");
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(directory));
        var database = synchronous ? "oasis_storage_sync" : "oasis_storage_async";
        var urls = new[] { "http://127.0.0.1:18003" };
        using var store = new DocumentStore { Urls = urls, Database = database }.Initialize();
        await store.Maintenance.Server.SendAsync(new CreateDatabaseOperation(new DatabaseRecord(database)));
        Assert.AreEqual(0L, (await store.Maintenance.SendAsync(new GetStatisticsOperation())).CountOfDocuments);
        var provider = new RavenDBOASIS(urls, database);
        var reportPath = Path.Combine(directory, $"{database}.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));

        var report = await CoreStorageConformance.RunAsync(provider, nameof(RavenDBOASIS), "native", synchronous,
            async checkpoint =>
            {
                await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(checkpoint));
                File.Move(reportPath + ".next", reportPath, overwrite: true);
            }, expectedDefaultDeletion: "absent");
        Assert.IsTrue(report.Succeeded,
            $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}; {report.Passed.Count} checks passed.");
        Assert.IsTrue(report.FixtureCleanupComplete);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, report.Passed.Count);

        using var session = store.OpenAsyncSession();
        var ids = new[] { report.RootId, report.ChildId, report.ImportId }.Concat(report.BatchIds)
            .Select(id => $"OasisHolons/{id}").ToArray();
        var documents = await session.LoadAsync<StoredHolon>(ids);
        foreach (var id in ids)
        {
            Assert.IsTrue(documents[id]?.IsDeleted == true, "Expected the exact owned tombstone.");
            session.Delete(id);
        }
        await session.SaveChangesAsync();
        Assert.AreEqual(0L, (await store.Maintenance.SendAsync(new GetStatisticsOperation())).CountOfDocuments);
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

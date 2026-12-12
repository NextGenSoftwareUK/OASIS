using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.IntegrationTests;

/// <summary>
/// HyperDrive auto replication, load balancing and failover for the two local stores, each on real files in an owned
/// temporary directory: LocalFile with the standard SQLite peer, and SQLite (which cannot be its own peer) with LocalFile.
/// </summary>
[TestClass, DoNotParallelize]
public class LocalStoresHyperDriveFeatureTests
{
    private static async Task RunOwned(Func<string, Task<HyperDriveFeatureConformance.Report>> run)
    {
        var directory = Directory.CreateTempSubdirectory("oasis-local-hyperdrive-");
        try
        {
            var report = await run(directory.FullName);
            Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}");
        }
        finally { directory.Delete(recursive: true); }
    }

    [TestMethod, TestCategory("HyperDriveFeatures")]
    public Task LocalFileWithSqlitePeer() => RunOwned(async directory =>
    {
        var provider = new LocalFileOASIS(storageDirectory: Path.Combine(directory, "localfile"));
        return await HyperDriveFeatureConformance.RunAsync(provider, ProviderType.LocalFileOASIS, "native");
    });

    [TestMethod, TestCategory("HyperDriveFeatures")]
    public Task SqliteWithLocalFilePeer() => RunOwned(async directory =>
    {
        using var provider = new SQLLiteDBOASIS.SQLLiteDBOASIS($"Data Source={Path.Combine(directory, "storage.sqlite")};Pooling=False");
        return await HyperDriveFeatureConformance.RunAsync(provider, ProviderType.SQLLiteDBOASIS, "native", null,
            peerDirectory => new LocalFileOASIS(storageDirectory: Path.Combine(peerDirectory, "peer-localfile")), ProviderType.LocalFileOASIS);
    });
}

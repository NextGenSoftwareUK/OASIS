using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.TelegramOASIS.IntegrationTests;

/// <summary>
/// HyperDrive replication, load balancing and failover on TelegramOASIS's holon store (MongoDB) against a SQLite peer.
/// Holon storage never calls the Telegram Bot API, so a syntactically valid local token is enough; the MongoDB server is a
/// disposable local container (never the shared Atlas cluster).
/// </summary>
[TestClass, DoNotParallelize]
public class TelegramHyperDriveFeatureTests
{
    [TestMethod]
    public async Task TelegramHolonStoreProvesTheThreeFeatures()
    {
        var mongo = Environment.GetEnvironmentVariable("OASIS_TELEGRAM_CONFORMANCE_MONGO");
        if (string.IsNullOrWhiteSpace(mongo)) Assert.Inconclusive("Set OASIS_TELEGRAM_CONFORMANCE_MONGO to a disposable local MongoDB.");
        var uri = new Uri(mongo.Replace("mongodb://", "http://"));
        Assert.IsTrue(uri.IsLoopback, "Only a disposable loopback MongoDB may be used.");
        var provider = new TelegramOASISProvider("123456:ci-local-holon-store-only", "http://127.0.0.1/unused", mongo);
        var hyperDrive = await HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        Assert.IsTrue(hyperDrive.Succeeded, $"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}");
    }
}

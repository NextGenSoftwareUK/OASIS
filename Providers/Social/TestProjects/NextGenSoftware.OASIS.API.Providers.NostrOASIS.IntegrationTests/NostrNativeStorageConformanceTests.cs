using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.NostrOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class NostrNativeStorageConformanceTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [DataTestMethod, DataRow(false), DataRow(true)]
    public async Task CoreStorageSuiteAgainstNostr(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixture))
            Assert.Inconclusive("Requires the disposable native Nostr CI fixture.");
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var directory = Path.GetFullPath(fixture!);
        Assert.AreEqual(Path.GetFullPath(Env("RUNNER_TEMP")), Path.GetDirectoryName(directory));
        StringAssert.StartsWith(Path.GetFileName(directory), "oasis-native.");
        var reportPath = Path.Combine(directory, synchronous ? "sync.json" : "async.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));

        // Each mode is its own Nostr author. The relay is shared and each run has a fresh encryption key, so anything one
        // mode leaves behind would otherwise be unreadable to the next and hide the first failure behind a second one.
        var secret = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Env("OASIS_NOSTR_SECRET") + (synchronous ? "/sync" : "/async"))));
        // The conformance report keeps only the failed contract; print the provider's own errors (disposable local relay).
        NextGenSoftware.OASIS.Common.OASISErrorHandling.OnError += (_, e) => Console.WriteLine($"provider error: {e.Reason} {e.Exception?.GetBaseException().Message}");
        var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var provider = new NostrOASIS(new[] { "ws://127.0.0.1:17777" }, secret, key);
        var report = await CoreStorageConformance.RunAsync(provider, provider.ProviderName, "native", synchronous,
            async checkpoint =>
            {
                await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(checkpoint));
                File.Move(reportPath + ".next", reportPath, overwrite: true);
            });

        Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}; {report.Passed.Count} checks passed.");
        Assert.IsTrue(report.FixtureCleanupComplete);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, report.Passed.Count);
        // A second instance of the same author must win over rapid writes made by the first: relays keep only the newest.
        var other = new NostrOASIS(new[] { "ws://127.0.0.1:17777" }, secret, key);
        Assert.IsFalse((await other.ActivateProviderAsync()).IsError);
        var holon = new NextGenSoftware.OASIS.API.Core.Holons.Holon { Id = Guid.NewGuid(), Name = "first-0" };
        for (var i = 0; i < 4; i++)
        {
            holon.Name = "first-" + i;
            Assert.IsFalse((await provider.SaveHolonAsync(holon, saveChildren: false)).IsError);
        }
        var held = (await other.LoadHolonAsync(holon.Id, loadChildren: false)).Result;
        held.Name = "second";
        Assert.IsFalse((await other.SaveHolonAsync(held, saveChildren: false)).IsError);
        Assert.AreEqual("second", (await provider.LoadHolonAsync(holon.Id, loadChildren: false)).Result.Name);
        Assert.IsFalse((await provider.DeleteHolonAsync(holon.Id)).IsError);
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

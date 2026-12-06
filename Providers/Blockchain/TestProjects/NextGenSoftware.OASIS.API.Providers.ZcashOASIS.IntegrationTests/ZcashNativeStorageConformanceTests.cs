using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.ZcashOASIS.IntegrationTests;

/// <summary>
/// Shared core storage suite against a disposable zcashd regtest node (address index on, a background miner) and an
/// offline Kubo node. The fixture funds a wallet-held transparent storage address from mature coinbase.
/// </summary>
[TestClass, DoNotParallelize]
public sealed class ZcashNativeStorageConformanceTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [DataTestMethod, DataRow(false), DataRow(true)]
    public async Task CoreStorageSuiteAgainstZcashRegtest(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixture))
            Assert.Inconclusive("Requires the disposable zcashd regtest CI fixture.");
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var directory = Path.GetFullPath(fixture!);
        Assert.AreEqual(Path.GetFullPath(Env("RUNNER_TEMP")), Path.GetDirectoryName(directory));
        StringAssert.StartsWith(Path.GetFileName(directory), "oasis-native.");
        var reportPath = Path.Combine(directory, synchronous ? "sync.json" : "async.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));

        var rpc = Env("OASIS_ZCASH_RPC");
        var kubo = Env("OASIS_ZCASH_KUBO");
        Assert.IsTrue(new Uri(rpc).IsLoopback && new Uri(kubo).IsLoopback, "The fixture endpoints must be local.");

        var provider = new ZcashOASIS(rpc, Env("OASIS_ZCASH_RPC_USER"), Env("OASIS_ZCASH_RPC_PASSWORD"), "regtest",
            storageAddress: Env("OASIS_ZCASH_STORAGE_ADDRESS"), kuboApi: kubo,
            encryptionKey: Convert.FromBase64String(Env("OASIS_ZCASH_STORAGE_KEY")));

        var report = await CoreStorageConformance.RunAsync(provider, provider.ProviderName, "native", synchronous,
            async checkpoint =>
            {
                await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(checkpoint));
                File.Move(reportPath + ".next", reportPath, overwrite: true);
            });

        if (!report.Succeeded)
        {
            var probes = new (string, Func<Task<string>>)[]
            {
                ("save", async () =>
                {
                    var probe = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), Username = "probe-" + Guid.NewGuid().ToString("N"), Email = Guid.NewGuid().ToString("N") + "@example.invalid" };
                    var saved = await provider.SaveAvatarAsync(probe);
                    return $"error={saved.IsError} saved={saved.IsSaved} count={saved.SavedCount} {saved.Message} {saved.Exception}";
                }),
                ("activate", async () =>
                {
                    var activation = await provider.ActivateProviderAsync();
                    return $"error={activation.IsError} result={activation.Result} {activation.Message} {activation.Exception}";
                }),
                ("avatar", async () => (await provider.LoadAvatarAsync(report.OwnerId)).Message),
                ("detail", async () => (await provider.LoadAvatarDetailAsync(report.OwnerId)).Message),
                ("holon", async () => (await provider.LoadHolonAsync(report.RootId, loadChildren: false)).Message),
                ("all", async () => (await provider.LoadAllHolonsAsync(loadChildren: false)).Message),
            };
            foreach (var (name, probe) in probes)
            {
                try { Console.WriteLine($"Diagnose({name}): {await probe()}"); }
                catch (Exception error) { Console.WriteLine($"Diagnose({name}): {error.GetType().Name} {error.Message}"); }
            }
        }
        Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}; {report.Passed.Count} checks passed.");
        Assert.IsTrue(report.FixtureCleanupComplete);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, report.Passed.Count);
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

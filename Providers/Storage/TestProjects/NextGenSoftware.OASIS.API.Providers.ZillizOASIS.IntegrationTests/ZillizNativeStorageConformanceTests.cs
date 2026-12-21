using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;


namespace NextGenSoftware.OASIS.API.Providers.ZillizOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public sealed class ZillizNativeStorageConformanceTests
{
    [DataTestMethod,DataRow(false),DataRow(true),Timeout(180000)]
    public async Task CoreStorageSuiteAgainstZilliz(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_ZILLIZ_CI_FIXTURE");
        if (string.IsNullOrEmpty(fixture))
            Assert.Inconclusive("Requires the disposable Zilliz CI fixture.");
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var directory = Path.GetFullPath(fixture!);
        StringAssert.StartsWith(Path.GetFileName(directory), "oasis-zilliz-");
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(directory));
        var mode = synchronous ? "sync" : "async";
        var endpoint = new Uri(Environment.GetEnvironmentVariable("OASIS_ZILLIZ_NATIVE_ENDPOINT")!);
        Assert.IsTrue(endpoint.IsLoopback && endpoint.Scheme == "http");
        var token = Environment.GetEnvironmentVariable("OASIS_ZILLIZ_CI_TOKEN")!;
        var database = $"oasis_storage_{mode}";
        var provider = new ZillizOASIS(endpoint.AbsoluteUri, token);
        var reportPath = Path.Combine(directory, $"{database}.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));

        bool identityVerified = false;
        var report = await CoreStorageConformance.RunAsync(provider, nameof(ZillizOASIS), "native", synchronous,
            async checkpoint =>
            {
                await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(checkpoint));
                File.Move(reportPath + ".next", reportPath, overwrite: true);
                if (!identityVerified && checkpoint.Passed.LastOrDefault() == "graph-save")
                {
                    var loaded = synchronous ? provider.LoadHolon(checkpoint.RootId, loadChildren:false) : await provider.LoadHolonAsync(checkpoint.RootId, loadChildren:false);
                    Assert.IsFalse(loaded.IsError); Assert.IsNotNull(loaded.Result);
                    Assert.IsTrue(loaded.Result.ProviderUniqueStorageKey.TryGetValue(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.ZillizOASIS, out var key));
                    Assert.IsFalse(loaded.Result.ProviderUniqueStorageKey.ContainsKey(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.MilvusOASIS));
                    var keyed = synchronous ? provider.LoadHolon(key!, loadChildren:false) : await provider.LoadHolonAsync(key!, loadChildren:false);
                    Assert.IsFalse(keyed.IsError); Assert.IsTrue(keyed.IsLoaded); Assert.AreEqual(checkpoint.RootId,keyed.Result.Id); identityVerified=true;
                }
            }, expectedDefaultDeletion: "absent");
        Console.WriteLine("ZILLIZ_NATIVE_OUTCOME:"+JsonSerializer.Serialize(new{sync=synchronous,passed=report.Passed.Count,total=26,phase=report.CurrentCase,contract=report.FailureContract,cleanup=report.FixtureCleanupComplete,providerKeyRoundTrip=identityVerified}));
        Assert.IsTrue(report.Succeeded,
            $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}; {report.Passed.Count} checks passed.");
        Assert.IsTrue(report.FixtureCleanupComplete);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, report.Passed.Count);

        using var client = new HttpClient { BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
        Assert.IsTrue(identityVerified);
        async Task<JsonElement> NativeAsync(string operation, object request)
        {
            using var response = await client.PostAsJsonAsync($"v2/vectordb/entities/{operation}", request);
            response.EnsureSuccessStatusCode();
            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.AreEqual(0, payload.RootElement.GetProperty("code").GetInt32(), $"Native Zilliz {operation} failed.");
            return payload.RootElement.Clone();
        }

        const string holons = "oasis_holons";
        var ids = new[] { report.RootId, report.ChildId, report.ImportId }.Concat(report.BatchIds)
            .Select(id => id.ToString("D")).ToArray();
        var stored = await NativeAsync("get", new { collectionName = holons, id = ids, outputFields = new[] { "id", "doc" }, consistencyLevel = "Strong" });
        var documents = stored.GetProperty("data").EnumerateArray().ToArray();
        CollectionAssert.AreEquivalent(ids, documents.Select(row => row.GetProperty("id").GetString()).ToArray());
        foreach (var row in documents)
        {
            using var record = JsonDocument.Parse(row.GetProperty("doc").GetString()!);
            Assert.AreNotEqual(DateTime.MinValue, record.RootElement.GetProperty("DeletedDate").GetDateTime());
        }
        await NativeAsync("delete", new { collectionName = holons, filter = $"id in {JsonSerializer.Serialize(ids)}" });
        foreach (var collection in new[] { holons, "oasis_avatars", "oasis_avatar_details" })
        {
            var remaining = await NativeAsync("query", new
            {
                collectionName = collection, filter = "id != \"\"", outputFields = new[] { "id" },
                consistencyLevel = "Strong", limit = 1
            });
            Assert.AreEqual(0, remaining.GetProperty("data").GetArrayLength(), $"Native collection {collection} must be empty.");
        }
        await File.WriteAllTextAsync(Path.Combine(directory,"identity-"+mode+".json"), JsonSerializer.Serialize(new{provider="ZillizOASIS",providerKeyRoundTrip=identityVerified,innerMilvusKeyAbsent=true,remainingNativeRows=0}));
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native",
            // Soft deletes keep the row; purge it natively so the next mode starts on empty collections.
            async id => { await NativeAsync("delete", new { collectionName = holons, filter = $"id in {JsonSerializer.Serialize(new[] { id.ToString("D") })}" }); });
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

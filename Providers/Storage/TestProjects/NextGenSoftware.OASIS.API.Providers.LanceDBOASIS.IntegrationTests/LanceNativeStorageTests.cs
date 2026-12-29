using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class LanceNativeStorageTests
{
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ShippingConstructorUsesRealLanceSdk(bool sync)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "Native CI fixture only.");
        var root = Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE")
            ?? throw new InvalidOperationException("Explicit owned fixture required."));
        var temp = Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!);
        Assert.AreEqual(temp, Path.GetDirectoryName(root));
        StringAssert.StartsWith(Path.GetFileName(root), "oasis-native.");
        Assert.AreEqual(Environment.GetEnvironmentVariable("GITHUB_RUN_ID"), File.ReadAllText(Path.Combine(root, ".owner")));
        var mode = sync ? "sync" : "async";
        var database = Path.Combine(root, "lance-" + mode);
        var reportPath = Path.Combine(root, mode + ".json");
        Assert.IsFalse(File.Exists(reportPath), "Preserve prior evidence; never overwrite another run.");
        using var provider = new LanceDBOASIS(database);
        var report = await CoreStorageConformance.RunAsync(provider, provider.ProviderName, "native", sync, async state =>
        {
            await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(state));
            File.Move(reportPath + ".next", reportPath, true);
        }, expectedDefaultDeletion: "absent");
        Assert.IsTrue(report.Succeeded, report.CurrentCase + ": " + report.FailureType + " " + report.FailureContract);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode,report.Passed.Count);
        Assert.IsTrue(report.FixtureCleanupComplete);
        Assert.IsNull(provider.SdkProcessId, "Deactivation must stop the owned SDK worker.");

        // Reopen the actual persisted dataset with another public provider instance and its native provider key.
        var id = Guid.NewGuid();
        var avatar = new Avatar { Id = id, Username = "lance-key-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid" };
        var activation = await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, activation.Message);
        var saved = await provider.SaveAvatarAsync(avatar);
        Assert.IsTrue(!saved.IsError && saved.IsSaved && saved.SavedCount == 1, saved.Message);
        var nativeKey = saved.Result.ProviderUniqueStorageKey[ProviderType.LanceDBOASIS];
        var stopped = await provider.DeActivateProviderAsync();
        Assert.IsFalse(stopped.IsError, stopped.Message);
        Assert.IsNull(provider.SdkProcessId);
        using var reopened = new LanceDBOASIS(database);
        Assert.IsFalse((await reopened.ActivateProviderAsync()).IsError);
        var loaded = sync ? reopened.LoadAvatarByProviderKey(nativeKey) : await reopened.LoadAvatarByProviderKeyAsync(nativeKey);
        Assert.IsFalse(loaded.IsError, loaded.Message);
        Assert.AreEqual(id, loaded.Result.Id);
        Assert.AreEqual(avatar.Username, loaded.Result.Username);
        var deleted = await reopened.DeleteAvatarAsync(id, softDelete: false);
        Assert.IsTrue(!deleted.IsError && deleted.IsDeleted, deleted.Message);

        if (!sync)
        {
            var actor = Guid.NewGuid();
            var holon = new Holon { Id = Guid.NewGuid(), Name = "lance-native-cql", CreatedByAvatarId = actor };
            var write = await reopened.SaveHolonAsync(holon, saveChildren: false);
            Assert.IsTrue(write.IsSaved && !write.IsError, write.Message);
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.LanceDBOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.LanceDBOASIS, new[] { holon.Id }).Result).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.LanceDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.LanceDBOASIS, reopened.QueryCapabilities) }).Result;
            var read = await reopened.ExecuteCosmicQueryAsync(plan);
            Assert.IsTrue(!read.IsError && read.Result.Count == 1 && read.Result[0].Id == holon.Id, read.Message);
            Assert.AreEqual(holon.Name, read.Result[0].Name);
            var remove = await reopened.DeleteHolonAsync(holon.Id);
            Assert.IsTrue(!remove.IsError && remove.IsDeleted, remove.Message);
        }
        var end = await reopened.DeActivateProviderAsync();
        Assert.IsFalse(end.IsError, end.Message);
        Assert.IsNull(reopened.SdkProcessId);

        var inspection = await Inspect(dataset: database);
        Assert.AreEqual(0, inspection.GetProperty("records").GetInt64(), "Independently inspect the real native table.");
        CollectionAssert.AreEqual(new[] { "key", "value" }, inspection.GetProperty("fields").EnumerateArray().Select(x => x.GetString()).ToArray());
        Assert.IsTrue(Directory.EnumerateFiles(database, "*", SearchOption.AllDirectories).Any(), "Real persisted Lance files required.");
        await File.WriteAllTextAsync(Path.Combine(root, mode + "-extra.json"), JsonSerializer.Serialize(new {
            providerKeyRoundTrip = true, freshInstanceRead = true, workerStopped = true, nativeRecords = 0,
            noDummyVector = true, nativeCql = !sync, backend = "@lancedb/lancedb", sdk = "0.41.0" }));
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }

    public sealed class NativeGeoVisit : Holon
    {
        public string ActivityCategory { get; set; } = "";
        public decimal DistanceMetres { get; set; }
    }

    [TestMethod]
    public async Task DerivedHolonFieldsPersistThroughRealSdkAndFreshInstance()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var root = Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE")!);
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(root));
        StringAssert.StartsWith(Path.GetFileName(root), "oasis-native.");
        Assert.AreEqual(Environment.GetEnvironmentVariable("GITHUB_RUN_ID"), File.ReadAllText(Path.Combine(root, ".owner")));
        var dataset = Path.Combine(root, "derived-lance");
        const decimal distance = 123.4567890123456789012345678m;
        var visit = new NativeGeoVisit { Name = "native derived visit", ActivityCategory = "nature walk",
            DistanceMetres = distance, MetaData = new() { ["exact"] = distance } };
        using (var writer = new LanceDBOASIS(dataset))
        {
            Assert.IsFalse((await writer.ActivateProviderAsync()).IsError);
            var saved = await writer.SaveHolonAsync(visit, saveChildren:false);
            Assert.IsTrue(!saved.IsError && saved.IsSaved && saved.SavedCount == 1, saved.Message);
            Assert.AreNotEqual(Guid.Empty, visit.Id);
            Assert.IsFalse((await writer.DeActivateProviderAsync()).IsError);
            Assert.IsNull(writer.SdkProcessId);
        }
        using (var reader = new LanceDBOASIS(dataset))
        {
            Assert.IsFalse((await reader.ActivateProviderAsync()).IsError);
            var loaded = await reader.LoadHolonAsync(visit.Id, loadChildren:false);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            Assert.IsInstanceOfType(loaded.Result, typeof(NativeGeoVisit));
            var actual = (NativeGeoVisit)loaded.Result;
            Assert.AreEqual(visit.Id, actual.Id);
            Assert.AreEqual("nature walk", actual.ActivityCategory);
            Assert.AreEqual(distance, actual.DistanceMetres);
            Assert.AreEqual(distance, Convert.ToDecimal(actual.MetaData["exact"]));
            var deleted = await reader.DeleteHolonAsync(visit.Id);
            Assert.IsTrue(!deleted.IsError && deleted.IsDeleted, deleted.Message);
            Assert.IsFalse((await reader.DeActivateProviderAsync()).IsError);
            Assert.IsNull(reader.SdkProcessId);
        }
        var inspection = await Inspect(dataset);
        Assert.AreEqual(0, inspection.GetProperty("records").GetInt64());
        await File.WriteAllTextAsync(Path.Combine(root, "derived-extra.json"), JsonSerializer.Serialize(new {
            runtimeTypePreserved=true, customFieldPreserved=true, decimalPreserved=true,
            freshInstanceRead=true, nativeRecords=0, workerStopped=true }));
    }


    [TestMethod]
    public async Task ApplicationTablesImportAndVirtuallyMapWithoutCreatingProviderTables()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var root = Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE")
            ?? throw new InvalidOperationException("Explicit owned fixture required."));
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(root));
        StringAssert.StartsWith(Path.GetFileName(root), "oasis-native.");
        Assert.AreEqual(Environment.GetEnvironmentVariable("GITHUB_RUN_ID"), File.ReadAllText(Path.Combine(root, ".owner")));
        var dataset = Path.Combine(root, "application-native");
        Assert.IsFalse(Directory.Exists(dataset));
        await RunSdk(dataset, """
            import { connect } from '@lancedb/lancedb';
            const db = await connect(process.argv[1]);
            try {
              const table = await db.createTable('inventory', [
                {id:'c', name:'Coffee', stock:8},
                {id:'a', name:'Tea', stock:2},
                {id:'b', name:'Coffee', stock:4},
              ]);
              table.close();
              console.log(JSON.stringify(true));
            } finally { db.close(); }
            """);

        using var provider = new LanceDBOASIS(dataset);
        INativeDataQueryProvider reader = provider;
        var sources = await reader.ListNativeDataSourcesAsync();
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual("inventory", sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync("inventory", null, 1);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("a", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var rest = await reader.ReadNativeRecordsAsync("inventory", first.Result.ContinuationToken, 2);
        Assert.IsFalse(rest.IsError, rest.Message);
        CollectionAssert.AreEqual(new[] { "b", "c" }, rest.Result.Records.Select(record => record.NativeKey).ToArray());
        Assert.IsNull(rest.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync("inventory", "name", "Coffee", new[] { "stock" }, 1);
        Assert.IsFalse(query.IsError, query.Message);
        var match = query.Result.Single();
        Assert.AreEqual(rest.Result.Records[0].NativeKey, match.NativeKey);
        Assert.AreEqual(4L, Convert.ToInt64(match.Fields.Single().Value));

        Assert.IsFalse((await provider.DeActivateProviderAsync()).IsError);
        Assert.IsNull(provider.SdkProcessId);
        var observation = await RunSdk(dataset, """
            import { connect } from '@lancedb/lancedb';
            const db = await connect(process.argv[1]);
            try {
              const table = await db.openTable('inventory');
              try { console.log(JSON.stringify({tables:await db.tableNames(), count:await table.countRows()})); }
              finally { table.close(); }
            } finally { db.close(); }
            """);
        Assert.AreEqual(3, observation.GetProperty("count").GetInt32());
        CollectionAssert.AreEqual(new[] { "inventory" }, observation.GetProperty("tables").EnumerateArray()
            .Select(value => value.GetString()).ToArray());
        await File.WriteAllTextAsync(Path.Combine(root, "native-data.json"),
            JsonSerializer.Serialize(new { passed = 1, workerStopped = true, sourceRecords = 3 }));
    }

    private static Task<JsonElement> Inspect(string dataset)
    {
        const string script = """
        import { connect } from '@lancedb/lancedb';
        const db = await connect(process.argv[1], {readConsistencyInterval: 0});
        try {
          const table = await db.openTable('oasis_records_v2');
          try { console.log(JSON.stringify({records:await table.countRows(),fields:(await table.schema()).fields.map(f=>f.name)})); }
          finally { table.close(); }
        } finally { db.close(); }
        """;
        return RunSdk(dataset, script);
    }

    private static async Task<JsonElement> RunSdk(string dataset, string script)
    {
        var start = new ProcessStartInfo("node") { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.Combine(AppContext.BaseDirectory, "LanceDbSdkBridge") };
        foreach (var arg in new[] { "--input-type=module", "-e", script, "--", dataset }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Native inspector did not start.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); process.WaitForExit(10000); throw; }
        await errors;
        Assert.AreEqual(0, process.ExitCode, "Independent real SDK inspection failed.");
        using var json = JsonDocument.Parse(await output);
        return json.RootElement.Clone();
    }
}

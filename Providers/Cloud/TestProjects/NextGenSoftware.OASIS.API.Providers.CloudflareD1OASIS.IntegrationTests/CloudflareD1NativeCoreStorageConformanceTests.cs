using System.Net.Http.Json;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider=NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.CloudflareD1OASIS;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.IntegrationTests;

[TestClass,DoNotParallelize]
public sealed class CloudflareD1NativeCoreStorageConformanceTests
{
    [DataTestMethod,DataRow(false),DataRow(true),Timeout(180000)]
    public async Task OfficialCloudflareD1Storage(bool synchronous)
    {
        Assert.AreEqual("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_D1_CI_FIXTURE")??throw new InvalidOperationException("Owned fixture required."));
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-d1-");
        var endpoint=new Uri(Environment.GetEnvironmentVariable("OASIS_D1_NATIVE_ENDPOINT")??throw new InvalidOperationException("Owned endpoint required."));
        Assert.IsTrue(endpoint.IsLoopback&&endpoint.Scheme=="http");
        using var provider=Provider.FromLocalExplorer(endpoint,"oasis-ci");
        Assert.AreEqual(ProviderType.CloudflareD1OASIS,provider.ProviderType.Value);
        var mode=synchronous?"sync":"async";var path=Path.Combine(fixture,mode+".json");
        Assert.IsFalse(File.Exists(path)||File.Exists(path+".next"));
        bool identityVerified=false;
        var report=await CoreStorageConformance.RunAsync(provider,"CloudflareD1OASIS","native",synchronous,async checkpoint=>{
            await File.WriteAllTextAsync(path+".next",JsonSerializer.Serialize(checkpoint));File.Move(path+".next",path,overwrite:true);
            if(!identityVerified&&checkpoint.Passed.LastOrDefault()=="graph-save"){
                var loaded=synchronous?provider.LoadHolon(checkpoint.RootId,loadChildren:false):await provider.LoadHolonAsync(checkpoint.RootId,loadChildren:false);
                Assert.IsFalse(loaded.IsError);Assert.IsNotNull(loaded.Result);
                Assert.IsTrue(loaded.Result.ProviderUniqueStorageKey.TryGetValue(ProviderType.CloudflareD1OASIS,out var key));
                using var reopened=Provider.FromLocalExplorer(endpoint,"oasis-ci");
                var activated=synchronous?reopened.ActivateProvider():await reopened.ActivateProviderAsync();
                Assert.IsFalse(activated.IsError);
                var keyed=synchronous?reopened.LoadHolon(key!,loadChildren:false):await reopened.LoadHolonAsync(key!,loadChildren:false);
                Assert.IsFalse(keyed.IsError);Assert.IsTrue(keyed.IsLoaded);Assert.AreEqual(checkpoint.RootId,keyed.Result.Id);
                identityVerified=true;
            }
        },cleanupSoftDeletedFixture:async (id,sync)=>{
            var cleaned=sync?provider.DeleteHolon(id,softDelete:false):await provider.DeleteHolonAsync(id,softDelete:false);
            return new NextGenSoftware.OASIS.Common.OASISResult<bool>(!cleaned.IsError&&cleaned.IsDeleted){IsError=cleaned.IsError,IsDeleted=cleaned.IsDeleted,Message=cleaned.Message};
        },expectedDefaultDeletion:"soft");
        Console.WriteLine("D1_NATIVE_OUTCOME:"+JsonSerializer.Serialize(new{sync=synchronous,passed=report.Passed.Count,total=CoreStorageConformance.ChecksPerMode,phase=report.CurrentCase,contract=report.FailureContract,cleanup=report.FixtureCleanupComplete,providerKeyRoundTrip=identityVerified}));
        Assert.IsTrue(report.Succeeded,report.CurrentCase+": "+report.FailureType+" "+report.FailureContract);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode,report.Passed.Count);Assert.IsTrue(report.FixtureCleanupComplete);Assert.IsTrue(identityVerified);
        await File.WriteAllTextAsync(Path.Combine(fixture,"identity-"+mode+".json"),JsonSerializer.Serialize(new{provider="CloudflareD1OASIS",providerKeyRoundTrip=identityVerified,transport="official-local-explorer-raw",hostedApiAccepted=false}));
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native",
            // Default deletes are soft; purge the tombstone so the independent D1 observation sees empty tables.
            async id => { var purged=await provider.DeleteHolonAsync(id,softDelete:false); if(purged.IsError)Console.WriteLine($"HYPERDRIVE_CLEANUP|purge {id}|{purged.Message}"); });
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }

    [TestMethod,Timeout(60000)]
    public async Task PopulatedLegacyRecordsArePreservedAndRejected()
    {
        Assert.AreEqual("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_D1_CI_FIXTURE")!);
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-d1-");
        var origin=new Uri(Environment.GetEnvironmentVariable("OASIS_D1_NATIVE_ENDPOINT")!);
        Assert.IsTrue(origin.IsLoopback&&origin.Scheme=="http");
        var endpoint=new Uri(origin,"d1/database/oasis-ci/raw");
        using var http=new System.Net.Http.HttpClient();
        var id=Guid.NewGuid().ToString();
        var payload=JsonSerializer.Serialize(new { id, name="owned legacy preservation fixture" });
        async Task<JsonElement> Query(string sql,params string[] parameters)
        {
            using var body=new System.Net.Http.StringContent(JsonSerializer.Serialize(new{sql,@params=parameters}),System.Text.Encoding.UTF8,"application/json");
            using var response=await http.PostAsync(endpoint,body);
            Assert.IsTrue(response.IsSuccessStatusCode);
            using var document=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.IsTrue(document.RootElement.GetProperty("success").GetBoolean());
            return document.RootElement.Clone();
        }
        await Query("CREATE TABLE IF NOT EXISTS oasis_holons (id TEXT NOT NULL PRIMARY KEY,parent_holon_id TEXT,holon_type INTEGER,is_deleted INTEGER DEFAULT 0,data_json TEXT)");
        await Query("INSERT INTO oasis_holons(id,data_json) VALUES (?,?)",id,payload);
        try
        {
            using var provider=Provider.FromLocalExplorer(origin,"oasis-ci");
            var activation=await provider.ActivateProviderAsync();
            Assert.IsTrue(activation.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
            StringAssert.Contains(activation.Message,"CLOUDFLARE_D1_LEGACY_MIGRATION_REQUIRED");
            var rows=await Query("SELECT data_json FROM oasis_holons WHERE id=?",id);
            Assert.AreEqual(payload,rows.GetProperty("result")[0].GetProperty("results").GetProperty("rows")[0][0].GetString());
            await File.WriteAllTextAsync(Path.Combine(fixture,"legacy-preservation.json"),JsonSerializer.Serialize(new{preservedAndRejected=true,ownedRows=1,hosted=false}));
        }
        finally { await Query("DELETE FROM oasis_holons WHERE id=?",id); }
    }

    [TestMethod, Timeout(60000)]
    public async Task NativeImportAndVirtualMappingReadApplicationTable()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var api = new Uri(Environment.GetEnvironmentVariable("OASIS_D1_NATIVE_ENDPOINT")
            ?? throw new InvalidOperationException("The official CI D1 fixture is required."));
        Assert.IsTrue(api.IsLoopback && api.Scheme == "http");
        var endpoint = new Uri(api, "d1/database/oasis-ci/raw");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        var table = "inventory_" + Guid.NewGuid().ToString("N");
        async Task Execute(string sql, params string[] parameters)
        {
            using var response = await http.PostAsJsonAsync(endpoint, new { sql, @params = parameters });
            response.EnsureSuccessStatusCode();
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.IsTrue(body.RootElement.GetProperty("success").GetBoolean());
            Assert.IsTrue(body.RootElement.GetProperty("result").EnumerateArray().All(batch =>
                batch.GetProperty("success").GetBoolean()));
        }

        await Execute($"CREATE TABLE {table} (id INTEGER PRIMARY KEY, name TEXT, stock INTEGER)");
        try
        {
            await Execute($"INSERT INTO {table} VALUES (?, ?, ?), (?, ?, ?), (?, ?, ?)",
                "1", "Tea", "2", "2", "Coffee", "4", "3", "Coffee", "8");
            using var provider = Provider.FromLocalExplorer(api, "oasis-ci");
            INativeDataQueryProvider reader = provider;

            var sources = await reader.ListNativeDataSourcesAsync();
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.IsTrue(sources.Result.Any(source => source.Name == table));
            Assert.IsFalse(sources.Result.Any(source => source.Name == "oasis_records_v2"));

            var first = await reader.ReadNativeRecordsAsync(table, null, 1);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var rest = await reader.ReadNativeRecordsAsync(table, first.Result.ContinuationToken, 2);
            Assert.IsFalse(rest.IsError, rest.Message);
            CollectionAssert.AreEqual(new[] { "2", "3" }, rest.Result.Records.Select(row => row.NativeKey).ToArray());
            Assert.IsNull(rest.Result.ContinuationToken);

            var selected = await reader.QueryNativeRecordsAsync(table, "name", "Coffee", new[] { "stock" }, 1);
            Assert.IsFalse(selected.IsError, selected.Message);
            var matched = selected.Result.Single();
            Assert.AreEqual(rest.Result.Records[0].NativeKey, matched.NativeKey);
            Assert.AreEqual(4L, matched.Fields.Single().Value);
            var after = await reader.ReadNativeRecordsAsync(table, null, 3);
            Assert.IsFalse(after.IsError, after.Message);
            CollectionAssert.AreEqual(new[] { "1", "2", "3" }, after.Result.Records.Select(row => row.NativeKey).ToArray());
        }
        finally
        {
            await Execute($"DROP TABLE {table}");
        }
        var fixture = Environment.GetEnvironmentVariable("OASIS_D1_CI_FIXTURE")
            ?? throw new InvalidOperationException("An owned receipt directory is required.");
        await File.WriteAllTextAsync(Path.Combine(fixture, "native-data.json"),
            JsonSerializer.Serialize(new { passed = 1, sourceTableRemoved = true }));
    }
}

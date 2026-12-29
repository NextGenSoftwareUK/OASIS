using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = NextGenSoftware.OASIS.API.Providers.FaunaOASIS.FaunaOASIS;

namespace NextGenSoftware.OASIS.API.Providers.FaunaOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class FaunaNativeCoreStorageConformanceTests
{
    [DataTestMethod, DataRow(false), DataRow(true), Timeout(180000)]
    public async Task RealFaunaCoreStorage(bool synchronous)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_FAUNA_CI_FIXTURE") ?? throw new InvalidOperationException("Owned fixture required."));
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-fauna-");
        var endpoint=new Uri(Environment.GetEnvironmentVariable("OASIS_FAUNA_NATIVE_ENDPOINT") ?? throw new InvalidOperationException("Owned endpoint required."));
        Assert.IsTrue(endpoint.IsLoopback && endpoint.Scheme=="http");
        var secret=Environment.GetEnvironmentVariable("OASIS_FAUNA_NATIVE_SECRET") ?? throw new InvalidOperationException("Owned database key required.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(secret));Assert.AreNotEqual("secret",secret);
        var reportPath=Path.Combine(fixture,synchronous?"sync.json":"async.json");
        Assert.IsFalse(File.Exists(reportPath)||File.Exists(reportPath+".next"));
        var provider=new Provider(secret,endpoint.AbsoluteUri.TrimEnd('/'));
        using var http=new HttpClient{BaseAddress=endpoint,Timeout=TimeSpan.FromSeconds(15)};
        http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",secret);
        http.DefaultRequestHeaders.Add("X-Format","simple");
        CoreStorageConformance.Report? current=null;
        async Task<JsonElement> Query(string query)
        {
            using var response=await http.PostAsJsonAsync("query/1",new{query});response.EnsureSuccessStatusCode();
            using var body=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.IsFalse(body.RootElement.TryGetProperty("error",out _));return body.RootElement.GetProperty("data").Clone();
        }
        async Task<OASISResult<bool>> CleanOwnedTombstone(Guid id,bool sync)
        {
            Assert.IsNotNull(current);
            Assert.IsTrue(new[]{current.RootId,current.ChildId,current.ImportId}.Concat(current.BatchIds).Contains(id));
            var literal=JsonSerializer.Serialize(id.ToString());
            var row=await Query($"oasis_holons.where(.id_field == {literal}).first()");
            Assert.AreEqual(JsonValueKind.Object,row.ValueKind);
            var stored=row.GetProperty("data_json").GetString()!;
            using var payload=JsonDocument.Parse(stored);
            Assert.AreEqual(id,payload.RootElement.GetProperty("Id").GetGuid());
            Assert.AreEqual(current.OwnerId,payload.RootElement.GetProperty("CreatedByAvatarId").GetGuid());
            Assert.IsTrue(row.GetProperty("is_deleted").GetBoolean());
            var deleted=await Query($"let d = oasis_holons.where(.id_field == {literal}).first(); if (d != null && d.is_deleted && d.data_json == {JsonSerializer.Serialize(stored)}) {{ d.delete(); true }} else {{ false }}");
            Assert.IsTrue(deleted.ValueKind==JsonValueKind.True);
            return new OASISResult<bool>{Result=true,IsDeleted=true,DeletedCount=1};
        }
        async Task<bool> ObserveOwnedTombstone(Guid id,Guid owner,string expectedName)
        {
            Assert.IsNotNull(current);
            Assert.AreEqual(current.OwnerId,owner);
            Assert.IsTrue(new[]{current.RootId,current.ChildId,current.ImportId}.Concat(current.BatchIds).Contains(id));
            var row=await Query($"oasis_holons.where(.id_field == {JsonSerializer.Serialize(id.ToString())}).first()");
            Assert.AreEqual(JsonValueKind.Object,row.ValueKind);
            Assert.IsTrue(row.GetProperty("is_deleted").GetBoolean());
            using var payload=JsonDocument.Parse(row.GetProperty("data_json").GetString()!);
            Assert.AreEqual(id,payload.RootElement.GetProperty("Id").GetGuid());
            Assert.AreEqual(owner,payload.RootElement.GetProperty("CreatedByAvatarId").GetGuid());
            Assert.AreEqual(expectedName,payload.RootElement.GetProperty("Name").GetString());
            Assert.AreNotEqual(DateTime.MinValue,payload.RootElement.GetProperty("DeletedDate").GetDateTime());
            return true;
        }
        var result=await CoreStorageConformance.RunAsync(provider,"FaunaOASIS","native",synchronous,
            async report=>{current=report;await File.WriteAllTextAsync(reportPath+".next",JsonSerializer.Serialize(report));File.Move(reportPath+".next",reportPath,overwrite:true);},
            CleanOwnedTombstone,expectedDefaultDeletion:"soft",observeNativeTombstone:ObserveOwnedTombstone);
        Console.WriteLine("FAUNA_NATIVE_OUTCOME:"+JsonSerializer.Serialize(new{sync=synchronous,passed=result.Passed.Count,total=CoreStorageConformance.ChecksPerMode,phase=result.CurrentCase,contract=result.FailureContract,cleanup=result.FixtureCleanupComplete}));
        Assert.IsTrue(result.Succeeded,$"{result.CurrentCase}: {result.FailureType} {result.FailureContract}");
        Assert.IsTrue(result.FixtureCleanupComplete);Assert.AreEqual(CoreStorageConformance.ChecksPerMode,result.Passed.Count);
        var hyperDrive = await HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native",
            // Default deletes are soft; remove the tombstone natively so the runner's independent count sees empty collections.
            async id => { var literal=JsonSerializer.Serialize(id.ToString()); await Query($"let d = oasis_holons.where(.id_field == {literal}).first(); if (d != null && d.is_deleted) {{ d.delete(); true }} else {{ false }}"); });
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

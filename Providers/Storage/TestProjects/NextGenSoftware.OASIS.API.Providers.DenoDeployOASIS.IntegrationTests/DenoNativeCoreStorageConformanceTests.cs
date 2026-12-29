using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider=NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.DenoDeployOASIS;

namespace NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.IntegrationTests;

[TestClass,DoNotParallelize]
public sealed class DenoNativeCoreStorageConformanceTests
{
    [DataTestMethod,DataRow(false),DataRow(true),Timeout(180000)]
    public async Task OfficialDenoKvStorage(bool synchronous)
    {
        Assert.AreEqual("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_DENO_CI_FIXTURE")??throw new InvalidOperationException("Owned fixture required."));
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-deno-");
        var endpoint=new Uri(Environment.GetEnvironmentVariable("OASIS_DENO_NATIVE_ENDPOINT")??throw new InvalidOperationException("Owned endpoint required."));
        Assert.IsTrue(endpoint.IsLoopback&&endpoint.Scheme=="http");
        var token=Environment.GetEnvironmentVariable("OASIS_DENO_NATIVE_TOKEN");Assert.IsFalse(string.IsNullOrWhiteSpace(token));
        var provider=new Provider(endpoint,token!);
        Assert.AreEqual(ProviderType.DenoDeployOASIS,provider.ProviderType.Value);
        var mode=synchronous?"sync":"async";var path=Path.Combine(fixture,mode+".json");
        Assert.IsFalse(File.Exists(path)||File.Exists(path+".next"));
        bool identityVerified=false;
        var report=await CoreStorageConformance.RunAsync(provider,"DenoDeployOASIS","native",synchronous,async checkpoint=>{
            await File.WriteAllTextAsync(path+".next",JsonSerializer.Serialize(checkpoint));File.Move(path+".next",path,overwrite:true);
            if(!identityVerified&&checkpoint.Passed.LastOrDefault()=="graph-save"){
                var loaded=synchronous?provider.LoadHolon(checkpoint.RootId,loadChildren:false):await provider.LoadHolonAsync(checkpoint.RootId,loadChildren:false);
                Assert.IsFalse(loaded.IsError);Assert.IsNotNull(loaded.Result);
                Assert.IsTrue(loaded.Result.ProviderUniqueStorageKey.TryGetValue(ProviderType.DenoDeployOASIS,out var key));
                var keyed=synchronous?provider.LoadHolon(key!,loadChildren:false):await provider.LoadHolonAsync(key!,loadChildren:false);
                Assert.IsFalse(keyed.IsError);Assert.IsTrue(keyed.IsLoaded);Assert.AreEqual(checkpoint.RootId,keyed.Result.Id);
                identityVerified=true;
            }
        },expectedDefaultDeletion:"absent");
        Console.WriteLine("DENO_NATIVE_OUTCOME:"+JsonSerializer.Serialize(new{sync=synchronous,passed=report.Passed.Count,total=26,phase=report.CurrentCase,contract=report.FailureContract,cleanup=report.FixtureCleanupComplete,providerKeyRoundTrip=identityVerified}));
        Assert.IsTrue(report.Succeeded,report.CurrentCase+": "+report.FailureType+" "+report.FailureContract);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode,report.Passed.Count);Assert.IsTrue(report.FixtureCleanupComplete);Assert.IsTrue(identityVerified);
        await File.WriteAllTextAsync(Path.Combine(fixture,"identity-"+mode+".json"),JsonSerializer.Serialize(new{provider="DenoDeployOASIS",providerKeyRoundTrip=identityVerified}));
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }

    [TestMethod]
    public async Task ApplicationKeysImportAndVirtuallyMapOnKvConnect()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var endpoint = Environment.GetEnvironmentVariable("OASIS_DENO_NATIVE_ENDPOINT")
            ?? throw new InvalidOperationException("The disposable KV Connect fixture is required.");
        Assert.IsTrue(new Uri(endpoint).IsLoopback);
        var access = Environment.GetEnvironmentVariable("OASIS_DENO_NATIVE_TOKEN")
            ?? throw new InvalidOperationException("The disposable KV Connect token is required.");
        var prefix = "app:notes:" + Guid.NewGuid().ToString("N") + ":";
        using var fixture = new DenoKvConnectBackend(endpoint, access, null);
        var alpha = prefix + "a";
        var beta = prefix + "b";
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        try
        {
            await fixture.PutAsync(alpha, "Tea");
            await fixture.PutAsync(beta, "Coffee");
            NativeConnectionGuard.AllowPrivateOverride = true;

            INativeDataQueryProvider reader = new Provider(new Uri(endpoint), access);
            var connection = new NativeConnection
                { ["connectUrl"] = endpoint, ["accessToken"] = access, ["prefixes"] = prefix };
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(prefix, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(prefix, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(alpha, first.Result.Records.Single().Fields["key"]);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(prefix, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            var original = second.Result.Records.Single();
            Assert.AreEqual(beta, original.Fields["key"]);
            Assert.IsNull(second.Result.ContinuationToken);

            var selected = await reader.QueryNativeRecordsAsync(prefix, "key", beta, new[] { "valueBase64" }, 1, connection);
            Assert.IsFalse(selected.IsError, selected.Message);
            var match = selected.Result.Single();
            Assert.AreEqual(original.NativeKey, match.NativeKey);
            Assert.AreEqual(Convert.ToBase64String("Coffee"u8), match.Fields.Single().Value);
            Assert.AreEqual("Tea", await fixture.GetAsync(alpha));
            Assert.AreEqual("Coffee", await fixture.GetAsync(beta));
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await fixture.DeleteAsync(alpha);
            await fixture.DeleteAsync(beta);
        }
        var receiptDirectory = Environment.GetEnvironmentVariable("OASIS_DENO_CI_FIXTURE")
            ?? throw new InvalidOperationException("An owned CI receipt directory is required.");
        await File.WriteAllTextAsync(Path.Combine(receiptDirectory, "native-data.json"),
            JsonSerializer.Serialize(new { passed = 1, applicationKeysRemoved = true }));
    }
}

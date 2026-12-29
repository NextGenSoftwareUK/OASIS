using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider=NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS.NetlifyBlobsOASIS;

namespace NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS.IntegrationTests;

[TestClass,DoNotParallelize]
public sealed class NetlifyBlobsNativeCoreStorageConformanceTests
{
    [DataTestMethod,DataRow(false),DataRow(true),Timeout(180000)]
    public async Task OfficialNetlifyBlobsStorage(bool synchronous)
    {
        Assert.AreEqual("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_NETLIFY_CI_FIXTURE")??throw new InvalidOperationException("Owned fixture required."));
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-netlify-");
        var endpoint=new Uri(Environment.GetEnvironmentVariable("OASIS_NETLIFY_NATIVE_ENDPOINT")??throw new InvalidOperationException("Owned endpoint required."));
        Assert.IsTrue(endpoint.IsLoopback&&endpoint.Scheme=="http");
        var token=Environment.GetEnvironmentVariable("OASIS_NETLIFY_NATIVE_TOKEN");Assert.IsFalse(string.IsNullOrWhiteSpace(token));
        using var provider=Provider.FromRuntime("oasis-ci",token!,endpoint,"oasis");
        Assert.AreEqual(ProviderType.NetlifyBlobsOASIS,provider.ProviderType.Value);
        var mode=synchronous?"sync":"async";var path=Path.Combine(fixture,mode+".json");
        Assert.IsFalse(File.Exists(path)||File.Exists(path+".next"));
        bool identityVerified=false;
        var report=await CoreStorageConformance.RunAsync(provider,"NetlifyBlobsOASIS","native",synchronous,async checkpoint=>{
            await File.WriteAllTextAsync(path+".next",JsonSerializer.Serialize(checkpoint));File.Move(path+".next",path,overwrite:true);
            if(!identityVerified&&checkpoint.Passed.LastOrDefault()=="graph-save"){
                var loaded=synchronous?provider.LoadHolon(checkpoint.RootId,loadChildren:false):await provider.LoadHolonAsync(checkpoint.RootId,loadChildren:false);
                Assert.IsFalse(loaded.IsError);Assert.IsNotNull(loaded.Result);
                Assert.IsTrue(loaded.Result.ProviderUniqueStorageKey.TryGetValue(ProviderType.NetlifyBlobsOASIS,out var key));
                var keyed=synchronous?provider.LoadHolon(key!,loadChildren:false):await provider.LoadHolonAsync(key!,loadChildren:false);
                Assert.IsFalse(keyed.IsError);Assert.IsTrue(keyed.IsLoaded);Assert.AreEqual(checkpoint.RootId,keyed.Result.Id);
                identityVerified=true;
            }
        },expectedDefaultDeletion:"absent");
        Console.WriteLine("NETLIFY_NATIVE_OUTCOME:"+JsonSerializer.Serialize(new{sync=synchronous,passed=report.Passed.Count,total=26,phase=report.CurrentCase,contract=report.FailureContract,cleanup=report.FixtureCleanupComplete,providerKeyRoundTrip=identityVerified}));
        Assert.IsTrue(report.Succeeded,report.CurrentCase+": "+report.FailureType+" "+report.FailureContract);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode,report.Passed.Count);Assert.IsTrue(report.FixtureCleanupComplete);Assert.IsTrue(identityVerified);
        await File.WriteAllTextAsync(Path.Combine(fixture,"identity-"+mode+".json"),JsonSerializer.Serialize(new{provider="NetlifyBlobsOASIS",providerKeyRoundTrip=identityVerified,transport="official-uncached-runtime",apiTransportAccepted=false}));
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

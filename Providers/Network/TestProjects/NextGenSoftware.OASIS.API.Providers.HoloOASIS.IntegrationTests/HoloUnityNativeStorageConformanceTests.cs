using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Xunit;
using Provider=NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity.HoloOASIS;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.IntegrationTests;

[CollectionDefinition(Name,DisableParallelization=true)]
public sealed class HoloUnityConductorCollection { public const string Name="Holo Unity isolated conductor"; }

[Collection(HoloUnityConductorCollection.Name)]
public sealed class HoloUnityNativeStorageConformanceTests
{
    [Theory,InlineData(false),InlineData(true)]
    public async Task ActualUnityConstructorUsesOfficialConductor(bool sync)
    {
        Assert.Equal("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var admin=new Uri(Environment.GetEnvironmentVariable("OASIS_HOLOCHAIN_ADMIN_URI")??throw new InvalidOperationException("Owned conductor required."));
        Assert.True(admin.IsLoopback&&admin.Scheme=="ws");
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE")??throw new InvalidOperationException("Owned fixture required."));
        Assert.Equal("holo-unity",Path.GetFileName(fixture));
        var reportPath=Path.Combine(fixture,sync?"sync.json":"async.json");Assert.False(File.Exists(reportPath)||File.Exists(reportPath+".next"));
        var provider=new Provider(admin.AbsoluteUri,useHoloNetwork:false);
        Assert.Equal(ProviderType.HoloOASIS,provider.ProviderType.Value);
        bool identityVerified=false;
        var report=await CoreStorageConformance.RunAsync(provider,"HoloOASIS.Unity","native",sync,async checkpoint=>{
            await File.WriteAllTextAsync(reportPath+".next",JsonSerializer.Serialize(checkpoint));File.Move(reportPath+".next",reportPath,overwrite:true);
            if(!identityVerified&&checkpoint.Passed.LastOrDefault()=="graph-save"){
                var loaded=sync?provider.LoadHolon(checkpoint.RootId,loadChildren:false):await provider.LoadHolonAsync(checkpoint.RootId,loadChildren:false);
                Assert.False(loaded.IsError);Assert.NotNull(loaded.Result);
                Assert.True(loaded.Result.ProviderUniqueStorageKey.TryGetValue(ProviderType.HoloOASIS,out var key));Assert.False(string.IsNullOrWhiteSpace(key));
                var keyed=sync?provider.LoadHolon(key!,loadChildren:false):await provider.LoadHolonAsync(key!,loadChildren:false);
                Assert.False(keyed.IsError);Assert.NotNull(keyed.Result);Assert.Equal(checkpoint.RootId,keyed.Result.Id);identityVerified=true;
            }
        });
        Console.WriteLine("HOLO_UNITY_NATIVE_OUTCOME:"+JsonSerializer.Serialize(new{sync,passed=report.Passed.Count,total=CoreStorageConformance.ChecksPerMode,phase=report.CurrentCase,contract=report.FailureContract,cleanup=report.FixtureCleanupComplete,providerKeyRoundTrip=identityVerified}));
        Assert.True(report.Succeeded,report.CurrentCase+": "+report.FailureType+" "+report.FailureContract);Assert.Equal(CoreStorageConformance.ChecksPerMode,report.Passed.Count);Assert.True(report.FixtureCleanupComplete);Assert.True(identityVerified);
        await File.WriteAllTextAsync(Path.Combine(fixture,sync?"identity-sync.json":"identity-async.json"),JsonSerializer.Serialize(new{provider="HoloOASIS.Unity",canonicalIdentity="HoloOASIS",providerKeyRoundTrip=identityVerified,newProviderIdentity=false,androidDeviceAccepted=false}));
        // HoloOASIS answers CQL only for a reviewed catalogue, so the three saved identities are enrolled as one.
        if (!sync) await NativeStorageCqlConformance.RunAsync(provider, ids =>
        {
            provider.ConfigurePublicQuery(ids[0], new System.Collections.Generic.HashSet<System.Guid>(ids));
            var opened = System.Threading.Tasks.Task.Run(() => provider.ActivateQuerySourceAsync(CancellationToken.None)).GetAwaiter().GetResult();
            if (opened.IsError) throw new System.InvalidOperationException(opened.Message, opened.Exception);
            return provider;
        }, Console.Out);
        var hyperDrive=await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider,provider.ProviderType.Value,"native");
        if(!hyperDrive.Succeeded&&System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT")=="1")throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

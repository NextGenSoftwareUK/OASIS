using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider=NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura.IntegrationTests;

[TestClass,DoNotParallelize]
public sealed class AuraNativeCoreStorageConformanceTests
{
    [DataTestMethod,DataRow(false),DataRow(true),Timeout(180000)]
    public async Task OfficialNeo4jStorage(bool synchronous)
    {
        Assert.AreEqual("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_AURA_CI_FIXTURE")??throw new InvalidOperationException("Owned fixture required."));
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-aura-");
        var endpoint=new Uri(Environment.GetEnvironmentVariable("OASIS_AURA_NATIVE_ENDPOINT")??throw new InvalidOperationException("Owned endpoint required."));
        Assert.IsTrue(endpoint.IsLoopback&&endpoint.Scheme=="bolt");
        var password=Environment.GetEnvironmentVariable("OASIS_AURA_CI_PASSWORD");Assert.IsFalse(string.IsNullOrWhiteSpace(password));
        using var observer=GraphDatabase.Driver(endpoint,AuthTokens.Basic("neo4j",password));
        async Task<long> Count(){await using var session=observer.AsyncSession();var row=await(await session.RunAsync("MATCH (n) RETURN count(n) AS count")).SingleAsync();return row["count"].As<long>();}
        Assert.AreEqual(0L,await Count(),"The owned graph must be empty before each mode.");
        var provider=new Provider(endpoint.AbsoluteUri,"neo4j",password!);
        Assert.AreEqual(ProviderType.Neo4jOASIS,provider.ProviderType.Value,"Aura is the canonical Neo4j identity.");
        Assert.IsFalse(typeof(IOASISSuperStar).IsAssignableFrom(provider.GetType()),"A database must not advertise a code generator that never generated code.");
        var mode=synchronous?"sync":"async";var reportPath=Path.Combine(fixture,mode+".json");
        Assert.IsFalse(File.Exists(reportPath)||File.Exists(reportPath+".next"));
        bool identityVerified=false;
        var report=await CoreStorageConformance.RunAsync(provider,"Neo4jOASIS.Aura","native",synchronous,async checkpoint=>{
            await File.WriteAllTextAsync(reportPath+".next",JsonSerializer.Serialize(checkpoint));File.Move(reportPath+".next",reportPath,overwrite:true);
            if(!identityVerified&&checkpoint.Passed.LastOrDefault()=="graph-save"){
                var loaded=synchronous?provider.LoadHolon(checkpoint.RootId,loadChildren:false):await provider.LoadHolonAsync(checkpoint.RootId,loadChildren:false);
                Assert.IsFalse(loaded.IsError);Assert.IsNotNull(loaded.Result);
                Assert.IsTrue(loaded.Result.ProviderUniqueStorageKey.TryGetValue(ProviderType.Neo4jOASIS,out var key));
                Assert.IsFalse(string.IsNullOrWhiteSpace(key));
                var keyed=synchronous?provider.LoadHolon(key!,loadChildren:false):await provider.LoadHolonAsync(key!,loadChildren:false);
                Assert.IsFalse(keyed.IsError);Assert.IsTrue(keyed.IsLoaded);Assert.AreEqual(checkpoint.RootId,keyed.Result.Id);
                identityVerified=true;
            }
        },expectedDefaultDeletion:"absent");
        Console.WriteLine("AURA_NATIVE_OUTCOME:"+JsonSerializer.Serialize(new{sync=synchronous,passed=report.Passed.Count,total=26,phase=report.CurrentCase,contract=report.FailureContract,cleanup=report.FixtureCleanupComplete,providerKeyRoundTrip=identityVerified}));
        Assert.IsTrue(report.Succeeded,report.CurrentCase+": "+report.FailureType+" "+report.FailureContract);
        Assert.AreEqual(26,report.Passed.Count);Assert.IsTrue(report.FixtureCleanupComplete);Assert.IsTrue(identityVerified);
        var remaining=await Count();Console.WriteLine("AURA_NATIVE_GRAPH:"+JsonSerializer.Serialize(new{sync=synchronous,remainingNativeNodes=remaining}));Assert.AreEqual(0L,remaining,"No owned graph or history nodes may remain.");
        await File.WriteAllTextAsync(Path.Combine(fixture,"identity-"+mode+".json"),JsonSerializer.Serialize(new{provider="Neo4jOASIS.Aura",providerKeyRoundTrip=identityVerified,remainingNativeNodes=remaining,falseCodeGenerationAdmissionRemoved=true}));
    }
}

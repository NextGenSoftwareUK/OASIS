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
        async Task<long> ValidateNativeGraph(bool requireMarker)
        {
            await using var session=observer.AsyncSession();
            var nodes=await(await session.RunAsync("MATCH (n) RETURN n")).ToListAsync(row=>row["n"].As<Neo4j.Driver.INode>());
            Assert.IsTrue(nodes.Count<=1,"No application, version or unknown metadata nodes may remain.");
            if(requireMarker)Assert.AreEqual(1,nodes.Count,"The required migration admission marker must remain.");
            if(nodes.Count==1){
                var marker=nodes[0];
                CollectionAssert.AreEquivalent(new[]{"CosmicMigrationRecordGate"},marker.Labels.ToArray());
                CollectionAssert.AreEquivalent(new[]{"HolonId","Format"},marker.Properties.Keys.ToArray());
                Assert.AreEqual("cosmic-migration-record-gate-schema-v1",marker["HolonId"]);
                Assert.IsTrue(marker["Format"] is long format&&format==1);
            }
            var relationships=await(await session.RunAsync("MATCH ()-[r]->() RETURN count(r) AS count")).SingleAsync();
            Assert.AreEqual(0L,relationships["count"].As<long>());
            return nodes.Count;
        }
        await ValidateNativeGraph(requireMarker:false);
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
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode,report.Passed.Count);Assert.IsTrue(report.FixtureCleanupComplete);Assert.IsTrue(identityVerified);
        var remaining=await ValidateNativeGraph(requireMarker:true);Console.WriteLine("AURA_NATIVE_GRAPH:"+JsonSerializer.Serialize(new{sync=synchronous,remainingNativeDataNodes=0,retainedSchemaMarkers=remaining}));
        await File.WriteAllTextAsync(Path.Combine(fixture,"identity-"+mode+".json"),JsonSerializer.Serialize(new{provider="Neo4jOASIS.Aura",providerKeyRoundTrip=identityVerified,remainingNativeDataNodes=0,retainedSchemaMarkers=remaining,falseCodeGenerationAdmissionRemoved=true}));
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

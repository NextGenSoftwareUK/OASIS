using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider=NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.FlyIOOASIS;

namespace NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.IntegrationTests;

[TestClass,DoNotParallelize]
public sealed class FlyIoNativeCoreStorageConformanceTests
{
    [DataTestMethod,DataRow(false),DataRow(true),Timeout(180000)]
    public async Task RealPostgresStorage(bool synchronous)
    {
        Assert.AreEqual("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_FLYIO_CI_FIXTURE")??throw new InvalidOperationException("Owned fixture required."));
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-flyio-");
        var password=Environment.GetEnvironmentVariable("OASIS_FLYIO_CI_PASSWORD");Assert.IsFalse(string.IsNullOrWhiteSpace(password));
        var port=int.Parse(Environment.GetEnvironmentVariable("OASIS_FLYIO_CI_PORT")!);Assert.IsTrue(port>0&&port<65536);
        var mode=synchronous?"sync":"async";
        var settings=new NpgsqlConnectionStringBuilder{Host="127.0.0.1",Port=port,Username="postgres",Password=password,Database="oasis_fly_"+mode,SslMode=SslMode.Disable,Timeout=10,CommandTimeout=15};
        await using(var empty=new NpgsqlConnection(settings.ConnectionString)){
            await empty.OpenAsync();await using var count=new NpgsqlCommand("SELECT count(*) FROM pg_tables WHERE schemaname='public'",empty);
            Assert.AreEqual(0L,await count.ExecuteScalarAsync(),"Owned database must begin without any public tables.");
        }
        var provider=new Provider(settings.ConnectionString);
        Assert.AreEqual(ProviderType.FlyIOOASIS,provider.ProviderType.Value);
        var path=Path.Combine(fixture,mode+".json");Assert.IsFalse(File.Exists(path)||File.Exists(path+".next"));
        bool identityVerified=false;
        var report=await CoreStorageConformance.RunAsync(provider,"FlyIOOASIS","native",synchronous,async checkpoint=>{
            await File.WriteAllTextAsync(path+".next",JsonSerializer.Serialize(checkpoint));File.Move(path+".next",path,overwrite:true);
            if(!identityVerified&&checkpoint.Passed.LastOrDefault()=="graph-save"){
                var loaded=synchronous?provider.LoadHolon(checkpoint.RootId,loadChildren:false):await provider.LoadHolonAsync(checkpoint.RootId,loadChildren:false);
                Assert.IsFalse(loaded.IsError);Assert.IsNotNull(loaded.Result);
                Assert.IsTrue(loaded.Result.ProviderUniqueStorageKey.TryGetValue(ProviderType.FlyIOOASIS,out var key));
                Assert.AreEqual(checkpoint.RootId.ToString(),key);
                Assert.IsFalse(loaded.Result.ProviderUniqueStorageKey.ContainsKey(ProviderType.PostgreSQLOASIS),"The delegated store must not stamp its inner provider identity.");
                var keyed=synchronous?provider.LoadHolon(key!,loadChildren:false):await provider.LoadHolonAsync(key!,loadChildren:false);
                Assert.IsFalse(keyed.IsError);Assert.IsTrue(keyed.IsLoaded);Assert.AreEqual(checkpoint.RootId,keyed.Result.Id);
                identityVerified=true;
            }
        },expectedDefaultDeletion:"absent");
        Console.WriteLine("FLYIO_NATIVE_OUTCOME:"+JsonSerializer.Serialize(new{sync=synchronous,passed=report.Passed.Count,total=26,phase=report.CurrentCase,contract=report.FailureContract,cleanup=report.FixtureCleanupComplete,providerKeyRoundTrip=identityVerified}));
        Assert.IsTrue(report.Succeeded,report.CurrentCase+": "+report.FailureType+" "+report.FailureContract);
        Assert.IsTrue(report.FixtureCleanupComplete);Assert.AreEqual(CoreStorageConformance.ChecksPerMode,report.Passed.Count);Assert.IsTrue(identityVerified);
        // Exact fixture maintenance follows the shipping default-delete checks; it never replaces them.
        await using var db=new NpgsqlConnection(settings.ConnectionString);await db.OpenAsync();
        await using var transaction=await db.BeginTransactionAsync();
        var ids=new[]{report.RootId,report.ChildId,report.ImportId}.Concat(report.BatchIds).ToArray();var removed=new List<Guid>();
        await using(var delete=new NpgsqlCommand("DELETE FROM oasis_holons WHERE id=ANY($1) AND is_deleted RETURNING id",db,transaction)){
            delete.Parameters.AddWithValue(ids);await using var reader=await delete.ExecuteReaderAsync();while(await reader.ReadAsync())removed.Add(reader.GetGuid(0));
        }
        CollectionAssert.AreEquivalent(ids,removed);
        foreach(var table in new[]{"oasis_avatars","oasis_avatar_details","oasis_holons"}){
            await using var count=new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM "+table+")",db,transaction);Assert.AreEqual(false,await count.ExecuteScalarAsync());
        }
        await transaction.CommitAsync();
        await File.WriteAllTextAsync(Path.Combine(fixture,"identity-"+mode+".json"),JsonSerializer.Serialize(new{provider="FlyIOOASIS",providerKeyRoundTrip=identityVerified,ownedTombstonesRemoved=removed.Count,nativeCurrentTablesEmpty=true}));
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native",
            // Remove any HyperDrive row natively so the runner's independent table counts see empty tables.
            async id => { await using var purgeDb=new NpgsqlConnection(settings.ConnectionString);await purgeDb.OpenAsync();
                await using var purge=new NpgsqlCommand("DELETE FROM oasis_holons WHERE id=$1",purgeDb);purge.Parameters.AddWithValue(id);await purge.ExecuteNonQueryAsync(); });
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}

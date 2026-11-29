using System.Diagnostics;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Holons;
using Provider=NextGenSoftware.OASIS.API.Providers.NileOASIS.NileOASIS;

namespace NextGenSoftware.OASIS.API.Providers.NileOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class NileWriteDiagnosticsTests
{
    [TestMethod, Timeout(120000)]
    public async Task CompareExplicitSessionProfilesWithTheSameConformancePayload()
    {
        Assert.AreEqual("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_NILE_CI_FIXTURE")!);
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-nile-");
        var outcomes=new List<object>();
        foreach(var profile in new[]{"pooled-reset","fresh-session","dedicated-no-reset"}) {
            var settings=new NpgsqlConnectionStringBuilder {
                Host="127.0.0.1",Port=int.Parse(Environment.GetEnvironmentVariable("OASIS_NILE_CI_PORT")!),
                Username="00000000-0000-0000-0000-000000000000",
                Password=Environment.GetEnvironmentVariable("OASIS_NILE_CI_PASSWORD"),Database="test",
                SslMode=SslMode.Disable,Timeout=10,CommandTimeout=15,
                Pooling=profile!="fresh-session",NoResetOnClose=profile=="dedicated-no-reset" };
            using var provider=new Provider(settings.ConnectionString);
            var activation=await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError,"Repaired activation is a diagnostic prerequisite.");
            var id=Guid.NewGuid();var marker="conformance-"+id.ToString("N");
            var avatar=new Avatar {Id=id,Username=marker,Email=marker+"@example.invalid",FirstName=marker,IsActive=true};
            var saved=await provider.SaveAvatarAsync(avatar);
            object? loaded=null;
            if(!saved.IsError&&saved.IsSaved) {
                var read=await provider.LoadAvatarAsync(id);
                loaded=new {read.IsError,read.IsLoaded,read.LoadedCount,Failure=Describe(read.Exception),
                    PayloadMatches=!read.IsError&&read.Result?.Id==id&&read.Result.FirstName==marker&&read.Result.IsActive};
            }
            var observerSettings=new NpgsqlConnectionStringBuilder(settings.ConnectionString){Pooling=false,NoResetOnClose=false};
            var builder=new NpgsqlDataSourceBuilder(observerSettings.ConnectionString);
            builder.ConfigureTypeLoading(options=>options.EnableTypeLoading(false));
            await using var observer=builder.Build();
            await using var connection=await observer.OpenConnectionAsync();
            await using var count=new NpgsqlCommand("SELECT count(*) FROM oasis_avatars WHERE id=$1",connection);
            count.Parameters.AddWithValue(id);
            var rows=Convert.ToInt64(await count.ExecuteScalarAsync());
            var deactivation=await provider.DeActivateProviderAsync();
            Assert.IsFalse(deactivation.IsError);
            outcomes.Add(new {Profile=profile,settings.Pooling,settings.NoResetOnClose,
                Save=new {saved.IsError,saved.IsSaved,saved.SavedCount,saved.ErrorCode,Failure=Describe(saved.Exception)},
                Read=loaded,NativeAvatarRows=rows});
        }
        var receipt=new {Source=Environment.GetEnvironmentVariable("EXPECTED_SOURCE"),
            Kind="native-write-diagnostic",PublicConstructor=true,WriteObserved=true,Profiles=outcomes,
            NativeStorageAcceptance=false,SharedAtlasCalls=0,
            PriorSerializableTransactionEvidence=46233678970};
        await File.WriteAllTextAsync(Path.Combine(fixture,"protocol.json"),JsonSerializer.Serialize(receipt));
        Console.WriteLine("NILE_PROTOCOL_OUTCOME:"+JsonSerializer.Serialize(receipt));
    }

    private static object? Describe(Exception? error)
    {
        if(error==null)return null;
        var chain=new List<object>();
        for(var current=error;current!=null&&chain.Count<5;current=current.InnerException) {
            var methods=new StackTrace(current).GetFrames()?.Take(8).Select(frame=>
                frame.GetMethod()?.DeclaringType?.FullName+"."+frame.GetMethod()?.Name).ToArray();
            chain.Add(new {Type=current.GetType().FullName,SqlState=(current as PostgresException)?.SqlState,Methods=methods});
        }
        return chain;
    }
}

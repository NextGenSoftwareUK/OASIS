using System.Data;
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
    [TestMethod, Timeout(90000)]
    public async Task ObservePublicWriteAndSerializableTransactionWithoutReplayingSuite()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_NILE_CI_FIXTURE")!);
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-nile-");
        var settings=new NpgsqlConnectionStringBuilder {
            Host="127.0.0.1",Port=int.Parse(Environment.GetEnvironmentVariable("OASIS_NILE_CI_PORT")!),
            Username="00000000-0000-0000-0000-000000000000",
            Password=Environment.GetEnvironmentVariable("OASIS_NILE_CI_PASSWORD"),Database="test",
            SslMode=SslMode.Disable,Timeout=10,CommandTimeout=15,Pooling=false };
        using var provider=new Provider(settings.ConnectionString);
        var activation=await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, "The already repaired activation is a diagnostic prerequisite.");
        var id=Guid.NewGuid();
        var avatar=new Avatar { Id=id,Username="owned-nile-write-"+id.ToString("N"),Email=id.ToString("N")+"@example.invalid" };
        var saved=await provider.SaveAvatarAsync(avatar);
        var builder=new NpgsqlDataSourceBuilder(settings.ConnectionString);
        builder.ConfigureTypeLoading(options=>options.EnableTypeLoading(false));
        await using var observer=builder.Build();
        long rows;
        await using(var connection=await observer.OpenConnectionAsync())
        await using(var count=new NpgsqlCommand("SELECT count(*) FROM oasis_avatars WHERE id=$1",connection)) {
            count.Parameters.AddWithValue(id); rows=Convert.ToInt64(await count.ExecuteScalarAsync());
        }
        var serializable=false;
        object? transactionFailure=null;
        var phase="begin";
        try {
            await using var connection=await observer.OpenConnectionAsync();
            await using var transaction=await connection.BeginTransactionAsync(IsolationLevel.Serializable);
            phase="first-query";
            await using (var one=new NpgsqlCommand("SELECT 1",connection,transaction))
                Assert.AreEqual(1,Convert.ToInt32(await one.ExecuteScalarAsync()));
            phase="isolation-readback";
            await using var query=new NpgsqlCommand("SHOW transaction_isolation",connection,transaction);
            var actual=Convert.ToString(await query.ExecuteScalarAsync());
            Assert.AreEqual("serializable",actual);
            phase="rollback"; await transaction.RollbackAsync(); serializable=true;
        } catch(Exception error) { transactionFailure=Describe(error); }
        var deactivation=await provider.DeActivateProviderAsync();
        Assert.IsFalse(deactivation.IsError);
        var receipt=new {
            Source=Environment.GetEnvironmentVariable("EXPECTED_SOURCE"),Kind="native-write-diagnostic",
            PublicConstructor=true,WriteObserved=true,Save=new {saved.IsError,saved.IsSaved,saved.SavedCount,
                saved.ErrorCode,Failure=Describe(saved.Exception)},NativeAvatarRows=rows,
            SerializableSucceeded=serializable,SerializablePhase=phase,TransactionFailure=transactionFailure,
            NativeStorageAcceptance=false,SharedAtlasCalls=0 };
        await File.WriteAllTextAsync(Path.Combine(fixture,"protocol.json"),JsonSerializer.Serialize(receipt));
        Console.WriteLine("NILE_PROTOCOL_OUTCOME:"+JsonSerializer.Serialize(receipt));
    }

    private static object? Describe(Exception? error)
    {
        if(error==null)return null;
        var chain=new List<object>();
        for(var current=error;current!=null&&chain.Count<5;current=current.InnerException) {
            var methods=new StackTrace(current).GetFrames()?.Take(10).Select(frame=>
                frame.GetMethod()?.DeclaringType?.FullName+"."+frame.GetMethod()?.Name).ToArray();
            chain.Add(new {Type=current.GetType().FullName,SqlState=(current as PostgresException)?.SqlState,Methods=methods});
        }
        return chain;
    }
}

using System.Text.Json;
using System.Security.Cryptography;
using Npgsql;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider=NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.PostgreSQLOASIS;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

[TestClass,DoNotParallelize]
public class PostgreSqlCoreStorageConformanceTests
{
    [DataTestMethod] [DataRow(false)] [DataRow(true)]
    public async Task CoreStorageSuiteAgainstRetainedPostgreSql(bool sync)
    {
        var connection=Environment.GetEnvironmentVariable("POSTGRESQLOASIS_CONNECTIONSTRING");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connection),"Use the existing retained PostgreSQL runner and protected secret.");
        var settings=new NpgsqlConnectionStringBuilder(connection);
        Assert.AreEqual("127.0.0.1",settings.Host);Assert.AreEqual(15432,settings.Port);
        Assert.AreEqual("oasis_provider_test",settings.Database);Assert.AreEqual("oasis_test",settings.Username);
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root!=null&&!Directory.Exists(Path.Combine(root.FullName,"Scripts","TestHosts")))root=root.Parent;
        Assert.IsNotNull(root);
        var work=Path.Combine(root.FullName,"TestResults","ProviderConformanceCurrent","PostgreSQLOASIS",sync?"sync":"async");
        Directory.CreateDirectory(work);var reportPath=Path.Combine(work,"report.json");
        Assert.IsFalse(File.Exists(reportPath)||File.Exists(reportPath+".next"),"Preserve original SQL conformance fixture before rerun.");
        using var lease=new FileStream(Path.Combine(work,"environment.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        async Task Checkpoint(CoreStorageConformance.Report report)
        {
            await using(var file=new FileStream(reportPath+".next",FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {await JsonSerializer.SerializeAsync(file,report);file.Flush(true);}
            File.Move(reportPath+".next",reportPath,overwrite:true);
        }
        var provider=new Provider(connection!);
        var before=await Snapshot(connection!);
        // Load by id returns a soft-deleted record with its deleted mark.
        var result=await CoreStorageConformance.RunAsync(provider,"PostgreSQLOASIS","native",sync,Checkpoint,expectedDefaultDeletion:"soft",
            cleanupSoftDeletedFixture: async (id, _) =>
            {
                await using var db = new NpgsqlConnection(connection!);
                await db.OpenAsync();
                await using var delete = new NpgsqlCommand("DELETE FROM oasis_holons WHERE id = $1 AND is_deleted", db);
                delete.Parameters.AddWithValue(id);
                var gone = await delete.ExecuteNonQueryAsync() == 1;
                return new NextGenSoftware.OASIS.Common.OASISResult<bool> { Result = gone, IsDeleted = gone, IsError = !gone };
            });
        var after=await Snapshot(connection!);
        // A karma award adds the avatar to the shared karma leaderboards. Those records, and only those, may change,
        // and only by gaining an entry: every entry already there must keep its score.
        var preserved=before.All(pair=>after.TryGetValue(pair.Key,out var count)&&count>=pair.Value||LeaderboardGainedOnly(pair.Key,after.Keys));
        await File.WriteAllTextAsync(Path.Combine(work,"existing-record-preservation.json"),JsonSerializer.Serialize(new {
            BeforeCount=before.Values.Sum(),AfterCount=after.Values.Sum(),Preserved=preserved,
            BeforeSha256=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",before.OrderBy(p=>p.Key).Select(p=>p.Key+":"+p.Value))))) }));
        if(!preserved){result.Succeeded=false;result.CurrentCase="existing-record-preservation";result.FailureType="System.InvalidOperationException";await Checkpoint(result);}
        Assert.IsTrue(preserved,"Every pre-existing public-table row must remain unchanged. "+Differences(before,after));
        Assert.IsTrue(result.Succeeded,result.CurrentCase+": "+result.FailureType);
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }

    private const string KarmaLeaderboardName =
        "^settings_avatar_00000000-0000-0000-0000-000000000000_leaderboard:Karma:[A-Za-z]+:[0-9]{8}$";

    private static bool LeaderboardGainedOnly(string before, IEnumerable<string> after)
    {
        var was = KarmaLeaderboard(before);
        if (was == null) return false;
        var now = after.Select(KarmaLeaderboard).FirstOrDefault(x => x != null && x.Value.Id == was.Value.Id);
        return now != null && now.Value.Name == was.Value.Name
            && now.Value.Scores.Count > was.Value.Scores.Count
            && was.Value.Scores.All(entry => now.Value.Scores.TryGetValue(entry.Key, out var score) && score == entry.Value);
    }

    // Null unless the row is a live karma leaderboard record.
    private static (string Id, string Name, Dictionary<string,long> Scores)? KarmaLeaderboard(string key)
    {
        if (!key.StartsWith("oasis_holons:", StringComparison.Ordinal)) return null;
        using var row = JsonDocument.Parse(key["oasis_holons:".Length..]);
        if (row.RootElement.GetProperty("is_deleted").GetBoolean()) return null;
        var column = row.RootElement.GetProperty("data_json");
        using var data = column.ValueKind == JsonValueKind.String ? JsonDocument.Parse(column.GetString()!) : null;
        var record = data?.RootElement ?? column;
        var name = record.TryGetProperty("Name", out var value) ? value.GetString() : null;
        if (name == null || !System.Text.RegularExpressions.Regex.IsMatch(name, KarmaLeaderboardName)) return null;
        using var entries = JsonDocument.Parse(record.GetProperty("MetaData").GetProperty("entries").GetString()!);
        return (row.RootElement.GetProperty("id").GetString()!, name, entries.RootElement.EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("AvatarId").GetString()!, entry => entry.GetProperty("Score").GetInt64()));
    }

    // Names each changed row and the columns and record fields that differ, or says it is gone.
    private static string Differences(Dictionary<string,int> before, Dictionary<string,int> after)
    {
        static (string Table, JsonElement Row) Parse(string key) => (key[..key.IndexOf(':')], JsonDocument.Parse(key[(key.IndexOf(':')+1)..]).RootElement);
        static Dictionary<string,string> Fields(JsonElement row)
        {
            var fields=new Dictionary<string,string>();
            foreach(var column in row.EnumerateObject())
                if(column.Name=="data_json" && column.Value.ValueKind==JsonValueKind.String)
                    foreach(var field in JsonDocument.Parse(column.Value.GetString()!).RootElement.EnumerateObject()) fields["data_json."+field.Name]=field.Value.GetRawText();
                else fields[column.Name]=column.Value.GetRawText();
            return fields;
        }
        static string Cut(string value) => value.Length > 90 ? value[..90] : value;
        var changed=before.Where(pair=>!after.TryGetValue(pair.Key,out var count)||count<pair.Value).Select(pair=>Parse(pair.Key)).ToList();
        var lines=changed.Take(4).Select(old=>
        {
            var id=old.Row.TryGetProperty("id",out var value)?value.GetRawText():"?";
            var now=after.Keys.Select(Parse).Where(x=>x.Table==old.Table&&x.Row.TryGetProperty("id",out var other)&&other.GetRawText()==id).ToList();
            var was=Fields(old.Row);
            var name=was.GetValueOrDefault("data_json.Name")+" "+was.GetValueOrDefault("data_json.Description");
            if(now.Count==0) return $"{old.Table} {id} [{Cut(name)}] GONE";
            var is_=Fields(now[0].Row);
            return $"{old.Table} {id} [{Cut(name)}] "+string.Join("; ",was.Keys.Union(is_.Keys).Where(f=>was.GetValueOrDefault(f)!=is_.GetValueOrDefault(f)).Select(f=>$"{f}: {Cut(was.GetValueOrDefault(f)??"-")} -> {Cut(is_.GetValueOrDefault(f)??"-")}"));
        });
        return $"{changed.Count} changed or gone: "+string.Join(" || ",lines);
    }

    private static async Task<Dictionary<string,int>> Snapshot(string connection)
    {
        await using var db=new NpgsqlConnection(connection);await db.OpenAsync();
        await using var tables=new NpgsqlCommand("SELECT tablename FROM pg_tables WHERE schemaname='public' ORDER BY tablename",db);
        var names=new List<string>();
        await using(var reader=await tables.ExecuteReaderAsync())while(await reader.ReadAsync())names.Add(reader.GetString(0));
        var rows=new Dictionary<string,int>();
        using var quoting=new NpgsqlCommandBuilder();
        foreach(var table in names){
            await using var command=new NpgsqlCommand("SELECT row_to_json(t)::text FROM public."+quoting.QuoteIdentifier(table)+" t",db);
            await using var reader=await command.ExecuteReaderAsync();
            while(await reader.ReadAsync()){
                // Kept readable, so a changed row can be named; the fixture database holds only test data.
                var key=table+":"+reader.GetString(0);
                rows[key]=rows.GetValueOrDefault(key)+1;
            }
        }
        return rows;
    }

    [DataTestMethod] [DataRow(false)] [DataRow(true)]
    public async Task PreservedParentReadAcknowledgement(bool sync)
    {
        var connection=Environment.GetEnvironmentVariable("POSTGRESQLOASIS_CONNECTIONSTRING");
        var settings=new NpgsqlConnectionStringBuilder(connection);
        Assert.AreEqual("127.0.0.1",settings.Host);Assert.AreEqual(15432,settings.Port);
        Assert.AreEqual("oasis_provider_test",settings.Database);
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root!=null&&!Directory.Exists(Path.Combine(root.FullName,"Scripts","TestHosts")))root=root.Parent;
        Assert.IsNotNull(root);
        var path=Path.Combine(root.FullName,"TestResults","ProviderConformanceCurrent","PostgreSQLOASIS",sync?"sync":"async","report.json");
        var report=JsonSerializer.Deserialize<CoreStorageConformance.Report>(await File.ReadAllTextAsync(path));
        Assert.IsNotNull(report);Assert.AreEqual("parent-query",report.CurrentCase);Assert.IsFalse(report.Succeeded);
        var before=await Snapshot(connection!);
        var provider=new Provider(connection!);
        var result=sync?provider.LoadHolonsForParent(report.RootId,loadChildren:false):await provider.LoadHolonsForParentAsync(report.RootId,loadChildren:false);
        Assert.IsFalse(result.IsError);Assert.IsTrue(result.IsLoaded);Assert.AreEqual(1,result.LoadedCount);
        Assert.IsNotNull(result.Result);var child=result.Result.Single();
        Assert.AreEqual(report.ChildId,child.Id);Assert.AreEqual(report.OwnerId,child.CreatedByAvatarId);
        var after=await Snapshot(connection!);
        Assert.AreEqual(before.Count,after.Count);Assert.IsTrue(before.All(pair=>after.GetValueOrDefault(pair.Key)==pair.Value),"Read regression cannot mutate any original row.");
    }
    [DataTestMethod] [DataRow(false)] [DataRow(true)]
    public async Task PreservedDetailReadAcknowledgement(bool sync)
    {
        var connection=Environment.GetEnvironmentVariable("POSTGRESQLOASIS_CONNECTIONSTRING");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connection));
        var settings=new NpgsqlConnectionStringBuilder(connection);
        Assert.AreEqual("127.0.0.1",settings.Host);Assert.AreEqual(15432,settings.Port);
        Assert.AreEqual("oasis_provider_test",settings.Database);
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root!=null&&!Directory.Exists(Path.Combine(root.FullName,"Scripts","TestHosts")))root=root.Parent;
        Assert.IsNotNull(root);
        var reportPath=Path.Combine(root.FullName,"TestResults","ProviderConformanceCurrent","PostgreSQLOASIS",sync?"sync":"async","report.json");
        var originalPath=Path.Combine(Path.GetDirectoryName(reportPath)!,"report-core-storage-v1.json");
        if(File.Exists(originalPath))reportPath=originalPath;
        var report=JsonSerializer.Deserialize<CoreStorageConformance.Report>(await File.ReadAllTextAsync(reportPath));
        Assert.IsNotNull(report);Assert.AreEqual("PostgreSQLOASIS",report.Provider);
        Assert.AreEqual("native",report.Mode);Assert.AreEqual(sync,report.Synchronous);
        Assert.AreEqual("detail-id",report.CurrentCase);Assert.IsFalse(report.Succeeded);
        var provider=new Provider(connection!);
        // Read the original known-committed fixture; no save/replay/cleanup or report rewrite.
        var result=sync?provider.LoadAvatarDetail(report.OwnerId):await provider.LoadAvatarDetailAsync(report.OwnerId);
        Assert.IsFalse(result.IsError);Assert.IsTrue(result.IsLoaded);Assert.AreEqual(1,result.LoadedCount);
        Assert.IsNotNull(result.Result);Assert.AreEqual(report.OwnerId,result.Result.Id);
        Assert.AreEqual(17,result.Result.Karma);Assert.AreEqual(31L,Convert.ToInt64(result.Result.XP));
        Assert.AreEqual("conformance-"+report.OwnerId.ToString("N"),result.Result.Username);
    }

}

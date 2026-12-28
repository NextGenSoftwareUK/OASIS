using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS.IntegrationTests;

[TestClass]
public class LitestreamAccountDeletionTests
{
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ADeletedAccountRecordsWhenItWasDeleted(bool synchronous)
    {
        var directory = Directory.CreateTempSubdirectory("oasis-litestream-deletion-");
        try
        {
            var file = Path.Combine(directory.FullName, "accounts.db");
            var provider = new LitestreamOASIS(file);
            await AccountDeletionTimeCheck.RunAsync(provider, synchronous, async id =>
            {
                await using var direct = new SqliteConnection($"Data Source={file}");
                await direct.OpenAsync();
                await using var read = direct.CreateCommand();
                read.CommandText = "SELECT data_json FROM oasis_avatars WHERE id=@id";
                read.Parameters.AddWithValue("@id", id.ToString());
                return (string)(await read.ExecuteScalarAsync())!;
            });
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }
}

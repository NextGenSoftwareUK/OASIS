using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS.IntegrationTests;

[TestClass]
public class LitestreamNativeDataTests
{
    [TestMethod]
    public async Task QueriesRestoredSqliteUploadWithImportIdentityAndNoWrites()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-litestream-native-");
        try
        {
            var file = Path.Combine(directory.FullName, "restored.db");
            await using (var database = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = file, Pooling = false }.ToString()))
            {
                await database.OpenAsync();
                await using var seed = database.CreateCommand();
                seed.CommandText = """
                    CREATE TABLE inventory (id INTEGER PRIMARY KEY, name TEXT NOT NULL, stock INTEGER NOT NULL);
                    INSERT INTO inventory VALUES (1, 'Tea', 2), (2, 'Coffee', 4), (3, 'Coffee', 8);
                    """;
                await seed.ExecuteNonQueryAsync();
            }

            var before = await File.ReadAllBytesAsync(file);
            var connection = new NativeConnection
            {
                ["fileName"] = Path.GetFileName(file),
                ["fileBase64"] = Convert.ToBase64String(before)
            };
            INativeDataQueryProvider provider = new LitestreamOASIS(":memory:");
            Assert.AreEqual(provider.DescribeNativeConnection(connection), provider.DescribeVirtualQueryConnection(connection));

            var source = await provider.ReadNativeRecordsAsync("inventory", null, 3, connection);
            Assert.IsFalse(source.IsError, source.Message);
            var query = await provider.QueryNativeRecordsAsync("inventory", "name", "Coffee", new[] { "stock" }, 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var matched = query.Result.Single();
            Assert.AreEqual(source.Result.Records[1].NativeKey, matched.NativeKey);
            Assert.AreEqual(4L, matched.Fields.Single().Value);
            CollectionAssert.AreEqual(before, await File.ReadAllBytesAsync(file));

            var refused = await provider.QueryNativeRecordsAsync("inventory", "name", "Coffee", new[] { "stock" }, 1);
            Assert.IsTrue(refused.IsError);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", refused.ErrorCode);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}

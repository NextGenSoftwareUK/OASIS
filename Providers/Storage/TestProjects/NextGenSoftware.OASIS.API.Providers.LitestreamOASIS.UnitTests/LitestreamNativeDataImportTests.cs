using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS.UnitTests;

[TestClass]
public class LitestreamNativeDataImportTests
{
    [TestMethod]
    public async Task ImportsAnUploadedRestoredDatabase()
    {
        var path = Path.Combine(Path.GetTempPath(), "oasis-litestream-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var database = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
            {
                database.Open();
                using var command = database.CreateCommand();
                command.CommandText = "CREATE TABLE customers (id INTEGER PRIMARY KEY, name TEXT); INSERT INTO customers VALUES (1,'Ada'),(2,'Bo');";
                command.ExecuteNonQuery();
            }
            var connection = new NativeConnection { ["fileName"] = "app.db", ["fileBase64"] = Convert.ToBase64String(File.ReadAllBytes(path)) };
            var reader = new LitestreamOASIS(":memory:");
            Assert.AreEqual("LitestreamOASIS", reader.NativeDataProviderType.ToString());

            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("customers", sources.Result.Single().Name);
            var page = await reader.ReadNativeRecordsAsync("customers", null!, 10, connection);
            Assert.IsFalse(page.IsError, page.Message);
            CollectionAssert.AreEqual(new object[] { "Ada", "Bo" }, page.Result.Records.Select(record => record.Fields["name"]).ToArray());

            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ReadNativeRecordsAsync("customers", null!, 5)).ErrorCode);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}

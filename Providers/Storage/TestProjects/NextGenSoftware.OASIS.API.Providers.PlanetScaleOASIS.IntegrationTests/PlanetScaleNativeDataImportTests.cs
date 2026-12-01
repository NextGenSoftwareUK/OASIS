using Microsoft.VisualStudio.TestTools.UnitTesting;
using MySqlConnector;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS.IntegrationTests;

/// <summary>Native data import against a disposable MySQL or MariaDB (OASIS_MYSQL_NATIVE_IMPORT_PASSWORD, root on 127.0.0.1:13306).</summary>
[TestClass]
[DoNotParallelize]
public class PlanetScaleNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_MYSQL_NATIVE_IMPORT_PASSWORD");
    private readonly string _database = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection(string? password = null) => new()
    {
        ["host"] = "127.0.0.1", ["port"] = "13306", ["database"] = _database, ["username"] = "root",
        ["password"] = password ?? Password!, ["sslMode"] = "disable"
    };

    private static async Task Execute(string sql)
    {
        await using var connection = new MySqlConnection(
            $"Server=127.0.0.1;Port=13306;User ID=root;Password={Password};SslMode=Disabled;AllowPublicKeyRetrieval=true;Pooling=false");
        await connection.OpenAsync();
        await using var command = new MySqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsTablesWithoutWritingToThem()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable MySQL configured.");
        await Execute($"CREATE DATABASE {_database}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Execute(
                $"CREATE TABLE {_database}.`order lines` (id bigint unsigned, line varchar(20), at datetime(6), total decimal(20,4), flag tinyint(1), photo varbinary(8), note text, PRIMARY KEY (id, line, at));" +
                $"INSERT INTO {_database}.`order lines` VALUES (9007199254740993,'a','2026-01-01 00:00:00.123456',1234567890123.4567,1,0x0102,NULL)," +
                "(9007199254740993,'b','2026-01-01 00:00:00',2,0,NULL,'x'),(9007199254740994,'a','2026-01-01 00:00:00',3,0,NULL,NULL);" +
                $"CREATE TABLE {_database}.loose (value int); CREATE TABLE {_database}.oasis_holons (id int PRIMARY KEY);");

            var reader = new PlanetScaleOASIS("Server=reader.invalid");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("order lines", sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("order lines", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            Assert.AreEqual(3, records.Select(record => record.NativeKey).Distinct().Count());
            var first = records[0].Fields;
            Assert.AreEqual(9007199254740993L, first["id"]);
            Assert.AreEqual(1234567890123.4567m, first["total"]);
            Assert.AreEqual(true, first["flag"]);
            Assert.AreEqual("AQI=", first["photo"]);
            Assert.IsNull(first["note"]);
            Assert.IsTrue(records.SelectMany(record => record.Fields.Values).All(NativeRecord.IsSupportedValue));

            foreach (var refused in new[] { "loose", "oasis_holons", "missing" })
                Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync(refused, null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);

            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
            var secured = Connection();
            secured.Remove("sslMode");
            StringAssert.Contains((await reader.ListNativeDataSourcesAsync(secured)).Message, "not a public address");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute($"DROP DATABASE IF EXISTS {_database}");
        }
    }
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Oracle.ManagedDataAccess.Client;

namespace NextGenSoftware.OASIS.API.Providers.OracleDBOASIS.IntegrationTests;

/// <summary>Native data import against a disposable Oracle Free (OASIS_ORACLE_NATIVE_IMPORT_PASSWORD, user appuser, 127.0.0.1:11521).</summary>
[TestClass]
[DoNotParallelize]
public class OracleNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_ORACLE_NATIVE_IMPORT_PASSWORD");

    private NativeConnection Connection(string? password = null) => new()
    {
        ["host"] = "127.0.0.1", ["port"] = "11521", ["serviceName"] = "FREEPDB1", ["username"] = "appuser",
        ["password"] = password ?? Password!, ["protocol"] = "tcp"
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsTables()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable Oracle configured.");
        await using var admin = new OracleConnection(
            $"User Id=appuser;Password={Password};Data Source=127.0.0.1:11521/FREEPDB1;Pooling=false");
        await admin.OpenAsync();
        async Task Execute(string sql)
        {
            await using var command = admin.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Execute("CREATE TABLE ORDERS (REGION VARCHAR2(10), ID NUMBER, MADE TIMESTAMP, TOTAL NUMBER(10,2), NOTE CLOB, RAWDATA RAW(4), PRIMARY KEY (REGION, ID, MADE))");
            await Execute("CREATE TABLE LOOSE (NOTE VARCHAR2(10))");
            await Execute("CREATE TABLE OASIS_HOLONS (ID NUMBER PRIMARY KEY)");
            foreach (var (region, id) in new[] { ("a", 1), ("a", 2), ("b", 1) })
                await Execute($"INSERT INTO ORDERS VALUES ('{region}', {id}, TIMESTAMP '2026-01-02 03:04:05.123456', 12.50, 'hello', HEXTORAW('0102'))");

            var reader = new OracleDBOASIS("User Id=reader;Password=unused;Data Source=reader.invalid/none");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "ORDERS" }, sources.Result.Select(source => source.Name).ToArray());

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("ORDERS", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            Assert.AreEqual(3, records.Select(record => record.NativeKey).Distinct().Count());
            var first = records[0].Fields;
            Assert.AreEqual("a", first["REGION"]);
            Assert.AreEqual(1L, first["ID"]);
            Assert.AreEqual(12.5m, first["TOTAL"]);
            Assert.AreEqual("hello", first["NOTE"]);
            Assert.AreEqual("AQI=", first["RAWDATA"]);
            Assert.AreEqual(new DateTime(2026, 1, 2, 3, 4, 5).AddTicks(1234560), first["MADE"]);
            Assert.IsTrue(records.SelectMany(record => record.Fields.Values).All(NativeRecord.IsSupportedValue));

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("OASIS_HOLONS", null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured.Remove("protocol");
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(secured)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute("DROP TABLE ORDERS PURGE");
            await Execute("DROP TABLE LOOSE PURGE");
            await Execute("DROP TABLE OASIS_HOLONS PURGE");
        }
    }
}

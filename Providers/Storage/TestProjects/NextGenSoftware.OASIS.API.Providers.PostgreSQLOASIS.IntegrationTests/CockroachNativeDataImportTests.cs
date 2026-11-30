using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

/// <summary>
/// The shared PostgreSQL reader against a disposable single-node CockroachDB (OASIS_COCKROACH_NATIVE_IMPORT=1, insecure,
/// 127.0.0.1:26257). CockroachDB's int is 64-bit.
/// </summary>
[TestClass]
[DoNotParallelize]
public class CockroachNativeDataImportTests
{
    private readonly string _database = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new()
    {
        ["host"] = "127.0.0.1", ["port"] = "26257", ["database"] = _database, ["username"] = "root",
        ["password"] = "not-used-by-an-insecure-node", ["sslMode"] = "disable"
    };

    private static async Task Execute(string database, string sql)
    {
        await using var connection = new NpgsqlConnection($"Host=127.0.0.1;Port=26257;Database={database};Username=root;SslMode=Disable;Pooling=false");
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsTables()
    {
        if (Environment.GetEnvironmentVariable("OASIS_COCKROACH_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable CockroachDB configured.");
        await Execute("defaultdb", $"CREATE DATABASE {_database}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Execute(_database, "CREATE TABLE customers (id int PRIMARY KEY, name text, balance numeric(20,4), joined timestamptz, active boolean)");
            await Execute(_database, "INSERT INTO customers VALUES (1,'Ada',1234567890123.4567,'2026-01-02T03:04:05Z',true),(2,'Bo',NULL,NULL,false),(10,'Cy',0,NULL,true)");
            await Execute(_database, "CREATE TABLE lines (o int, l text, PRIMARY KEY (o, l))");
            await Execute(_database, "INSERT INTO lines VALUES (1,'a'),(1,'b'),(2,'a')");
            await Execute(_database, "CREATE TABLE oasis_holons (id int PRIMARY KEY)");

            var reader = new PostgreSQLOASIS("Host=reader.invalid");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEquivalent(new[] { "customers", "lines" }, sources.Result.Select(source => source.Name).ToArray());

            foreach (var (table, expected) in new[] { ("customers", 3), ("lines", 3) })
            {
                var records = new List<NativeRecord>();
                string token = null!;
                do
                {
                    var page = await reader.ReadNativeRecordsAsync(table, token, 1, Connection());
                    Assert.IsFalse(page.IsError, page.Message);
                    records.AddRange(page.Result.Records);
                    token = page.Result.ContinuationToken;
                    Assert.IsTrue(records.Count <= expected, "paging did not advance");
                } while (token != null);
                Assert.AreEqual(expected, records.Select(record => record.NativeKey).Distinct().Count());
                if (table != "customers") continue;
                Assert.AreEqual(1L, records[0].Fields["id"]);
                Assert.AreEqual(1234567890123.4567m, records[0].Fields["balance"]);
                Assert.AreEqual(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), records[0].Fields["joined"]);
                Assert.IsNull(records[1].Fields["balance"]);
                Assert.AreEqual("[\"10\"]", records[2].NativeKey);
            }
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute("defaultdb", $"DROP DATABASE IF EXISTS {_database} CASCADE");
        }
    }
}

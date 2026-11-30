using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DuckDB.NET.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.DuckDBOASIS;

[TestClass]
public class DuckDbNativeDataImportTests
{
    private static NativeConnection Upload(string sql)
    {
        var directory = Directory.CreateTempSubdirectory("oasis-duckdb-test-").FullName;
        try
        {
            var path = Path.Combine(directory, "source.duckdb");
            using (var database = new DuckDBConnection($"Data Source={path}"))
            {
                database.Open();
                using var command = database.CreateCommand();
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
            return new NativeConnection { ["fileName"] = "shop.duckdb", ["fileBase64"] = Convert.ToBase64String(File.ReadAllBytes(path)) };
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static DuckDBOASIS Reader() => new("Data Source=:memory:");

    private const string Shop = "CREATE TABLE customers(id INTEGER PRIMARY KEY, name VARCHAR, balance DECIMAL(10,2), tags VARCHAR[], big HUGEINT);" +
        "INSERT INTO customers VALUES (1,'Ada',10.50,['a','b'],170141183460469231731687303715884105727),(2,'Bo',NULL,NULL,NULL),(3,'Cy',0,[],1);" +
        "CREATE TABLE notes(body VARCHAR); INSERT INTO notes VALUES ('x'),('y');" +
        "CREATE VIEW everything AS SELECT * FROM customers;";

    [TestMethod]
    public async Task ListsBaseTablesOnlyWithCounts()
    {
        var sources = await Reader().ListNativeDataSourcesAsync(Upload(Shop));
        Assert.IsFalse(sources.IsError, sources.Message);
        CollectionAssert.AreEqual(new[] { "customers", "notes" }, sources.Result.Select(source => source.Name).ToArray());
        Assert.AreEqual(3L, sources.Result[0].EstimatedRecordCount);
    }

    [TestMethod]
    public async Task PagesByRowIdWithPrimaryKeyOrRowIdKeysAndSupportedScalars()
    {
        var connection = Upload(Shop);
        var first = await Reader().ReadNativeRecordsAsync("customers", null, 2, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(2, first.Result.Records.Count);
        Assert.AreEqual("[1]", first.Result.Records[0].NativeKey);
        var fields = first.Result.Records[0].Fields;
        Assert.AreEqual("Ada", fields["name"]);
        Assert.AreEqual(10.50m, fields["balance"]);
        Assert.AreEqual("[\"a\",\"b\"]", fields["tags"]);
        Assert.AreEqual("170141183460469231731687303715884105727", fields["big"]);
        Assert.IsNull(first.Result.Records[1].Fields["balance"]);

        var rest = await Reader().ReadNativeRecordsAsync("customers", first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(rest.IsError, rest.Message);
        Assert.AreEqual("[3]", rest.Result.Records.Single().NativeKey);
        Assert.IsNull(rest.Result.ContinuationToken);

        var notes = await Reader().ReadNativeRecordsAsync("notes", null, 10, connection);
        Assert.IsTrue(notes.Result.Records.All(record => record.NativeKey.StartsWith("rowid:", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ViewsAndUnknownTablesAreRefused()
    {
        var connection = Upload(Shop);
        foreach (var name in new[] { "everything", "missing", "customers\"; DROP TABLE notes; --" })
        {
            var read = await Reader().ReadNativeRecordsAsync(name, null, 10, connection);
            Assert.IsTrue(read.IsError, name);
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", read.ErrorCode);
        }
    }

    [TestMethod]
    public async Task AViewOverAServerFileIsNeverEvaluated()
    {
        var secret = Path.Combine(Path.GetTempPath(), "oasis-duckdb-secret-" + Guid.NewGuid().ToString("N") + ".csv");
        File.WriteAllText(secret, "value\nserver-secret\n");
        try
        {
            var path = secret.Replace(Path.DirectorySeparatorChar, '/');
            var connection = Upload("CREATE TABLE ok(a INTEGER); CREATE VIEW leak AS SELECT * FROM read_csv('" + path + "');");
            var sources = await Reader().ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "ok" }, sources.Result.Select(source => source.Name).ToArray());
            var read = await Reader().ReadNativeRecordsAsync("leak", null, 10, connection);
            Assert.IsTrue(read.IsError);
        }
        finally { File.Delete(secret); }
    }

    [TestMethod]
    public async Task BadUploadsAreRefused()
    {
        foreach (var connection in new NativeConnection[]
        {
            null,
            new() { ["fileName"] = "a.duckdb", ["fileBase64"] = "not base64!" },
            new() { ["fileName"] = "a.duckdb", ["fileBase64"] = Convert.ToBase64String(new byte[64]) },
            new() { ["fileName"] = "../a.duckdb", ["fileBase64"] = "AAAA" },
        })
        {
            var sources = await Reader().ListNativeDataSourcesAsync(connection);
            Assert.IsTrue(sources.IsError);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", sources.ErrorCode, sources.Message);
        }
    }
}

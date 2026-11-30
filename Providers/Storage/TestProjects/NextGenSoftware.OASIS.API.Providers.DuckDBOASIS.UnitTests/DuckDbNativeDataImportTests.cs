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
    public async Task DeclaredSchemaReportsScalarDomainsAndKeepsTheFileReadOnly()
    {
        var connection = Upload("""CREATE TABLE "sale items" (business VARCHAR, id UUID, total DECIMAL(12,4),""" +
            " enabled BOOLEAN NOT NULL, units BIGINT, PRIMARY KEY (business,id));" +
            " CREATE TABLE nested(values_list VARCHAR[]); CREATE VIEW hidden AS SELECT * FROM nested;");
        var reader = Reader();
        var schema = await reader.DiscoverNativeSchemaAsync("sale items", connection);
        Assert.IsFalse(schema.IsError, schema.Message);
        Assert.AreEqual(NativeDataSchemaEvidence.Declared, schema.Result.Evidence);
        Assert.AreEqual(0, schema.Result.SampledRecords);
        Assert.AreEqual("duckdb-file:shop.duckdb", schema.Result.ConnectionIdentity);
        var fields = schema.Result.Fields.ToDictionary(field => field.Name);
        Assert.AreEqual(5, fields.Count);
        Assert.AreEqual(typeof(string), fields["business"].ValueType);
        Assert.IsTrue(fields["business"].IsPrimaryKey);
        Assert.IsFalse(fields["business"].Nullable);
        Assert.AreEqual(typeof(Guid), fields["id"].ValueType);
        Assert.IsTrue(fields["id"].IsPrimaryKey);
        Assert.AreEqual(typeof(decimal), fields["total"].ValueType);
        Assert.IsTrue(fields["total"].Nullable);
        Assert.AreEqual(typeof(bool), fields["enabled"].ValueType);
        Assert.IsFalse(fields["enabled"].Nullable);
        Assert.AreEqual(typeof(long), fields["units"].ValueType);
        var nested = await reader.DiscoverNativeSchemaAsync("nested", connection);
        Assert.AreEqual("NATIVE_SCHEMA_UNSUPPORTED", nested.ErrorCode);
        Assert.IsNull(nested.Result);
        var hidden = await reader.DiscoverNativeSchemaAsync("hidden", connection);
        Assert.AreEqual("NATIVE_SCHEMA_INVALID", hidden.ErrorCode);
        Assert.IsNull(hidden.Result);
        var bad = await reader.DiscoverNativeSchemaAsync("sale items");
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", bad.ErrorCode);
    }

    [TestMethod]
    public async Task VirtualReadFiltersBeforeLimitAndKeepsImportedCompositeIdentity()
    {
        var source = Upload("CREATE TABLE entries (tenant INTEGER, id INTEGER, label VARCHAR COLLATE NOCASE," +
            " active BOOLEAN, payload VARCHAR NOT NULL, PRIMARY KEY (tenant,id));" +
            " INSERT INTO entries VALUES (1,1,'a',true,'other case'),(1,2,'A',false,'inactive'),(1,3,'A',true,'selected');" +
            " CREATE TABLE unkeyed(label VARCHAR);");
        var reader = Reader();
        var filters = new[] { new System.Collections.Generic.KeyValuePair<string, object>("label", "A"),
            new System.Collections.Generic.KeyValuePair<string, object>("active", true) };
        var virtualRows = await reader.QueryNativeRecordsAsync("entries", filters, new[] { "payload" }, 1, source);
        var imported = await reader.ReadNativeRecordsAsync("entries", null, 3, source);
        Assert.IsFalse(virtualRows.IsError, virtualRows.Message);
        Assert.IsFalse(imported.IsError, imported.Message);
        var row = virtualRows.Result.Single();
        Assert.AreEqual(imported.Result.Records[2].NativeKey, row.NativeKey);
        Assert.AreEqual("selected", row.Fields["payload"]);
        Assert.AreEqual(1, row.Fields.Count);

        var unkeyed = await reader.QueryNativeRecordsAsync("unkeyed", "label", "A", new[] { "label" }, 1, source);
        Assert.AreEqual("NATIVE_QUERY_INVALID", unkeyed.ErrorCode);
        var wrongDomain = await reader.QueryNativeRecordsAsync("entries", "id", "3", new[] { "payload" }, 1, source);
        Assert.AreEqual("NATIVE_QUERY_INVALID", wrongDomain.ErrorCode);
        Assert.IsNull(wrongDomain.Result);
    }

    [TestMethod]
    public async Task VirtualShapesPreserveNullsStableKeysAndIndependentBounds()
    {
        var source = Upload("CREATE TABLE items(id INTEGER PRIMARY KEY, label VARCHAR, enabled BOOLEAN);" +
            " INSERT INTO items VALUES (2,'second',true),(1,'first',NULL);");
        var reader = Reader();
        var columns = new[] { new NativeProjectionColumn("label", "text", typeof(string)),
            new NativeProjectionColumn("label", "duplicate", typeof(string)),
            new NativeProjectionColumn("enabled", "active", typeof(bool), nullable: true) };
        var projection = await reader.QueryNativeProjectionRecordsAsync("items", Array.Empty<NativeRecordFilter>(), columns, 1, source);
        Assert.IsFalse(projection.IsError, projection.Message);
        var projected = projection.Result.Single();
        Assert.AreEqual("[1]", projected.NativeKey);
        Assert.AreEqual("first", projected.Cells[0].Value);
        Assert.AreEqual("first", projected.Cells[1].Value);
        Assert.AreEqual(NativeProjectionValueState.Null, projected.Cells[2].State);
        var identity = await reader.QueryNativeProjectionRecordsAsync("items", Array.Empty<NativeRecordFilter>(),
            Array.Empty<NativeProjectionColumn>(), 1, source);
        Assert.IsFalse(identity.IsError, identity.Message);
        Assert.AreEqual(projected.NativeKey, identity.Result.Single().NativeKey);
        Assert.AreEqual(0, identity.Result.Single().Cells.Count);
        var wrongDomain = await reader.QueryNativeProjectionRecordsAsync("items", Array.Empty<NativeRecordFilter>(),
            new[] { new NativeProjectionColumn("label", "wrong", typeof(bool)) }, 1, source);
        Assert.AreEqual("NATIVE_PROJECTION_QUERY_INVALID", wrongDomain.ErrorCode);

        var snapshot = await reader.QueryNativeSnapshotRecordsAsync("items", Array.Empty<NativeRecordFilter>(),
            new[] { "label", "enabled" }, 200, source);
        Assert.IsFalse(snapshot.IsError, snapshot.Message);
        Assert.IsFalse(snapshot.IsSaved);
        CollectionAssert.AreEqual(new[] { "[1]", "[2]" }, snapshot.Result.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(snapshot.Result[0].Fields["enabled"]);
        var tooMany = await reader.QueryNativeSnapshotRecordsAsync("items", Array.Empty<NativeRecordFilter>(), new[] { "label" }, 201, source);
        Assert.AreEqual("NATIVE_QUERY_INVALID", tooMany.ErrorCode);
        var ordinary = await reader.QueryNativePredicateRecordsAsync("items", Array.Empty<NativeRecordFilter>(), new[] { "label" }, 2, source);
        Assert.AreEqual("NATIVE_QUERY_INVALID", ordinary.ErrorCode);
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

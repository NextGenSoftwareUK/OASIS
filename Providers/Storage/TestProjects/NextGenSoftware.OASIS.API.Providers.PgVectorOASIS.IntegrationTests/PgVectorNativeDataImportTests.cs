using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PgVectorOASIS.IntegrationTests;

/// <summary>Native data import against a disposable pgvector PostgreSQL (OASIS_PGVECTOR_NATIVE_IMPORT_PASSWORD, 127.0.0.1:15432).</summary>
[TestClass]
[DoNotParallelize]
public class PgVectorNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_PGVECTOR_NATIVE_IMPORT_PASSWORD");
    private readonly string _schema = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new()
    {
        ["host"] = "127.0.0.1", ["port"] = "15432", ["database"] = "postgres", ["username"] = "postgres",
        ["password"] = Password!, ["sslMode"] = "disable", ["schema"] = _schema
    };

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(
            $"Host=127.0.0.1;Port=15432;Database=postgres;Username=postgres;Password={Password};Pooling=false");
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsTableWithAVectorColumn()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable pgvector PostgreSQL configured.");
        await Execute($"CREATE EXTENSION IF NOT EXISTS vector; CREATE SCHEMA {_schema};");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Execute($"CREATE TABLE {_schema}.documents (id int PRIMARY KEY, title text, embedding vector(3));" +
                $"INSERT INTO {_schema}.documents VALUES (1,'a','[1,2,3]'),(2,'b',NULL);");
            var reader = new PgVectorOASIS("Host=reader.invalid");
            Assert.AreEqual("PgVectorOASIS", reader.NativeDataProviderType.ToString());
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("documents", sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync("documents", null!, 1, Connection());
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("a", first.Result.Records.Single().Fields["title"]);
            Assert.AreEqual("[1,2,3]", first.Result.Records.Single().Fields["embedding"]);
            var rest = await reader.ReadNativeRecordsAsync("documents", first.Result.ContinuationToken, 5, Connection());
            Assert.IsFalse(rest.IsError, rest.Message);
            Assert.IsNull(rest.Result.Records.Single().Fields["embedding"]);
            Assert.IsNull(rest.Result.ContinuationToken);
            // Virtual mappings query the same table in place, filtering in PostgreSQL before the limit.
            var match = await reader.QueryNativeRecordsAsync("documents", "title", "b", new[] { "title" }, 1, Connection());
            Assert.IsFalse(match.IsError, match.Message);
            Assert.AreEqual(rest.Result.Records.Single().NativeKey, match.Result.Single().NativeKey);
            Assert.AreEqual("b", match.Result.Single().Fields["title"]);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute($"DROP SCHEMA IF EXISTS {_schema} CASCADE");
        }
    }
}

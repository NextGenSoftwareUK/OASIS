using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public sealed class CockroachVirtualProjectionTests
{
    [TestMethod]
    public async Task MatchesBeforeLimitAndKeepsTheStableNativeIdentity()
    {
        Assert.AreEqual("1", Environment.GetEnvironmentVariable("OASIS_COCKROACH_VIRTUAL_CI"),
            "The disposable CockroachDB fixture must be started by the qualification workflow.");
        var database = "virtual" + Guid.NewGuid().ToString("N");
        await Execute("defaultdb", $"CREATE DATABASE {database}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Execute(database, "CREATE TABLE customers (id INT PRIMARY KEY, region STRING, payload STRING)");
            await Execute(database, """
                INSERT INTO customers VALUES (1, 'east', 'filtered-id'), (2, 'west', 'filtered-region'),
                  (10, 'east', 'first-match'), (11, 'east', 'second-match')
                """);
            var connection = new NativeConnection
            {
                ["host"] = "127.0.0.1", ["port"] = "26257", ["database"] = database,
                ["username"] = "root", ["password"] = "unused-by-insecure-fixture", ["sslMode"] = "disable"
            };
            INativeDataQueryProvider reader = new CockroachDBOASIS("Host=reader.invalid");
            var query = await reader.QueryNativePredicateRecordsAsync("customers",
                [
                    new NativeRecordFilter("id", CosmicQueryComparisonOperator.GreaterThan, 1L),
                    new NativeRecordFilter("region", CosmicQueryComparisonOperator.Equal, "east")
                ], ["payload"], 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var match = query.Result.Single();
            Assert.AreEqual("[\"10\"]", match.NativeKey);
            Assert.AreEqual("first-match", match.Fields["payload"]);
            Assert.AreEqual(1, match.Fields.Count);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute("defaultdb", $"DROP DATABASE IF EXISTS {database} CASCADE");
        }
    }

    private static async Task Execute(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(
            $"Host=127.0.0.1;Port=26257;Database={database};Username=root;SslMode=Disable;Pooling=false");
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

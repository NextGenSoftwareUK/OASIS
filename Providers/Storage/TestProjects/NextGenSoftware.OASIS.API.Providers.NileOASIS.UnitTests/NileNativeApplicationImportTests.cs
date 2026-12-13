using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.NileOASIS.UnitTests;

[TestClass]
[DoNotParallelize]
public sealed class NileNativeApplicationImportTests
{
    [TestMethod]
    public async Task ReadsApplicationRowsAndProjectsTheExactMatchOnNile()
    {
        const string source = "track4_customers";
        const string user = "00000000-0000-0000-0000-000000000000";
        const string password = "password";
        var portText = Environment.GetEnvironmentVariable("OASIS_NILE_TRACK4_PORT");
        Assert.IsTrue(int.TryParse(portText, out var port) && port is > 1023 and <= 65535, "The owned Nile container must supply its published port.");
        var setup = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = port, Database = "test", Username = user,
            Password = password, SslMode = SslMode.Disable, Pooling = false
        };
        Assert.AreEqual("1", Environment.GetEnvironmentVariable("OASIS_NILE_TRACK4_IMPORT"),
            "Run against the owned official Nile fixture supplied by CI.");
        await using var writer = new NpgsqlConnection(setup.ConnectionString);
        await writer.OpenAsync();
        await ExecuteAsync(writer, "CREATE TABLE track4_customers (id bigint PRIMARY KEY, region text, payload text)");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await ExecuteAsync(writer, """
                INSERT INTO track4_customers VALUES
                    (1, 'east', 'excluded-by-id'), (2, 'west', 'excluded-by-region'),
                    (10, 'east', 'first-match'), (11, 'east', 'second-match')
                """);
            INativeDataQueryProvider reader = new NileOASIS("Host=reader.invalid");
            Assert.AreEqual(ProviderType.NileOASIS, reader.NativeDataProviderType);
            var settings = new NativeConnection
            {
                ["host"] = "127.0.0.1", ["port"] = portText!, ["database"] = "test",
                ["username"] = user, ["password"] = password, ["sslMode"] = "disable"
            };
            var sources = await reader.ListNativeDataSourcesAsync(settings);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.IsTrue(sources.Result.Any(item => item.Name == source));

            var first = await reader.ReadNativeRecordsAsync(source, null, 1, settings);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("[\"1\"]", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var rest = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 10, settings);
            Assert.IsFalse(rest.IsError, rest.Message);
            Assert.AreEqual(3, rest.Result.Records.Count);
            Assert.IsNull(rest.Result.ContinuationToken);

            var projected = await reader.QueryNativePredicateRecordsAsync(source,
                [
                    new NativeRecordFilter("id", CosmicQueryComparisonOperator.NotEqual, 1L),
                    new NativeRecordFilter("region", CosmicQueryComparisonOperator.Equal, "east")
                ], ["payload"], 1, settings);
            Assert.IsFalse(projected.IsError, projected.Message);
            var row = projected.Result.Single();
            Assert.AreEqual("[\"10\"]", row.NativeKey);
            Assert.AreEqual("first-match", row.Fields["payload"]);
            Assert.AreEqual(1, row.Fields.Count);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await ExecuteAsync(writer, "DROP TABLE track4_customers");
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

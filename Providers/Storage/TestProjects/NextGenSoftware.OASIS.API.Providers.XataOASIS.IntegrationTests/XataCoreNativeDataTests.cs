using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.XataOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class XataCoreNativeDataTests
{
    [TestMethod]
    public async Task ImportsBranchRowsAndProjectsNativeTypesThroughXataPostgreSql()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var password = Environment.GetEnvironmentVariable("OASIS_TRACK4_XATA_PASSWORD");
        Assert.IsFalse(string.IsNullOrWhiteSpace(password));
        var connection = new NativeConnection
        {
            ["host"] = "127.0.0.1", ["port"] = "15438", ["database"] = "postgres",
            ["username"] = "postgres", ["password"] = password!, ["schema"] = "track4",
            ["sslMode"] = "disable"
        };
        var bootstrap = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = 15438, Database = "postgres", Username = "postgres",
            Password = password, SslMode = SslMode.Disable, Pooling = false
        };
        await using (var database = new NpgsqlConnection(bootstrap.ConnectionString))
        {
            await database.OpenAsync();
            await using var seed = database.CreateCommand();
            seed.CommandText =
                "CREATE SCHEMA track4; CREATE TABLE track4.people (id integer PRIMARY KEY, name text, active boolean NOT NULL); " +
                "INSERT INTO track4.people VALUES (1, 'Ada', TRUE), (2, 'Alan', FALSE);";
            await seed.ExecuteNonQueryAsync();
        }

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new XataCoreNativeDataReader();
            Assert.AreEqual(ProviderType.XataOASIS, reader.NativeDataProviderType);
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("people", sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync("people", null!, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("[\"1\"]", first.Result.Records.Single().NativeKey);
            Assert.IsFalse(string.IsNullOrEmpty(first.Result.ContinuationToken));
            var second = await reader.ReadNativeRecordsAsync("people", first.Result.ContinuationToken!, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("[\"2\"]", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);
            var projection = await reader.QueryNativeRecordsAsync("people", "active", true, ["name", "active"], 2, connection);
            Assert.IsFalse(projection.IsError, projection.Message);
            Assert.AreEqual("Ada", projection.Result.Single().Fields["name"]);
            Assert.AreEqual(true, projection.Result.Single().Fields["active"]);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}

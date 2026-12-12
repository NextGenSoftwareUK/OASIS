using Microsoft.VisualStudio.TestTools.UnitTesting;
using MySqlConnector;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS.IntegrationTests;

/// <summary>Virtual mapping queries against the same disposable MySQL or MariaDB as the import test.</summary>
[TestClass]
[DoNotParallelize]
public class PlanetScaleVirtualQueryTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_MYSQL_NATIVE_IMPORT_PASSWORD");
    private readonly string _database = "native" + Guid.NewGuid().ToString("N");

    [TestMethod]
    public async Task FiltersInTheServerBeforeTheLimitWithImportIdentity()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable MySQL configured.");
        async Task Execute(string sql)
        {
            await using var admin = new MySqlConnection(
                $"Server=127.0.0.1;Port=13306;User ID=root;Password={Password};SslMode=Disabled;AllowPublicKeyRetrieval=true;Pooling=false;CharSet=utf8mb4");
            await admin.OpenAsync();
            await using var command = new MySqlCommand(sql, admin);
            await command.ExecuteNonQueryAsync();
        }
        var connection = new NativeConnection
        {
            ["host"] = "127.0.0.1", ["port"] = "13306", ["database"] = _database, ["username"] = "root", ["password"] = Password!,
            ["sslMode"] = "disable"
        };
        await Execute($"CREATE DATABASE {_database} CHARACTER SET utf8mb4");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Execute($"CREATE TABLE {_database}.customers (id int PRIMARY KEY, name varchar(40), balance decimal(10,2), active tinyint(1), ref char(36), joined datetime(6), score double, seen timestamp NULL);" +
                $"INSERT INTO {_database}.customers VALUES (1,'Ada ',1.5,1,'11111111-1111-1111-1111-111111111111','2026-01-02 00:00:00',1.5,'2026-01-02 00:00:00')," +
                "(2,'Ada',NULL,0,NULL,'2026-01-03 00:00:00',2,NULL),(3,NULL,3,1,NULL,'2026-01-04 00:00:00',NULL,NULL),(10,'x😀',4,0,NULL,NULL,3,NULL);");
            var reader = new PlanetScaleOASIS("Server=reader.invalid");

            var imported = await reader.ReadNativeRecordsAsync("customers", null!, 10, connection);
            Assert.IsFalse(imported.IsError, imported.Message);

            async Task Matches(string expected, params NativeRecordFilter[] filters)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("customers", filters, new[] { "id" }, 50, connection);
                Assert.IsFalse(found.IsError, found.Message);
                Assert.AreEqual(expected, string.Join(",", found.Result.Select(record => record.Fields["id"])),
                    $"{filters[0].Field} {filters[0].Function} {filters[0].Operator} {filters[0].Value}");
            }
            NativeRecordFilter F(string field, CosmicQueryComparisonOperator operation, object value,
                NativeRecordFunction function = NativeRecordFunction.None) => new(field, operation, value, function);
            const CosmicQueryComparisonOperator Equal = CosmicQueryComparisonOperator.Equal;
            const CosmicQueryComparisonOperator NotEqual = CosmicQueryComparisonOperator.NotEqual;
            const CosmicQueryComparisonOperator Greater = CosmicQueryComparisonOperator.GreaterThan;

            await Matches("2", F("name", Equal, "Ada"));                       // trailing space is significant
            await Matches("", F("name", Equal, "ada"));                        // ordinal, case sensitive
            await Matches("1,3,10", F("name", NotEqual, "Ada"));               // null counts as not equal
            await Matches("1,2", F("name", Equal, "Ad", NativeRecordFunction.StartsWith));
            await Matches("1", F("name", Equal, "a ", NativeRecordFunction.EndsWith));
            await Matches("10", F("name", Equal, "😀", NativeRecordFunction.Contains));
            await Matches("2,10", F("name", Equal, 3L, NativeRecordFunction.Utf16Length));  // the emoji counts twice
            await Matches("2", F("balance", NotEqual, "x"));                   // a string only differs from a missing number
            await Matches("1,3", F("active", Equal, true));
            await Matches("", F("active", Equal, 1));                          // a boolean column is not a number
            await Matches("3,10", F("id", Greater, 2));
            await Matches("1", F("ref", Equal, Guid.Parse("11111111-1111-1111-1111-111111111111")));
            await Matches("3", F("joined", Greater, new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc)));
            await Matches("1", F("seen", Equal, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc)));
            await Matches("2,10", F("score", Greater, 1.5));
            await Matches("", F("id", Equal, "1"));                            // a string literal never matches a number

            var limited = await reader.QueryNativeRecordsAsync("customers", "active", true, new[] { "name", "balance" }, 1, connection);
            Assert.IsFalse(limited.IsError, limited.Message);
            var row = limited.Result.Single();
            Assert.AreEqual(imported.Result.Records[0].NativeKey, row.NativeKey);
            Assert.AreEqual("Ada ", row.Fields["name"]);
            Assert.AreEqual(imported.Result.Records[0].Fields["balance"], row.Fields["balance"]);
            Assert.AreEqual(2, row.Fields.Count);

            Assert.AreEqual("NATIVE_QUERY_INVALID", (await reader.QueryNativeRecordsAsync("customers", "missing", 1, new[] { "id" }, 5, connection)).ErrorCode);
            Assert.AreEqual("NATIVE_QUERY_INVALID", (await reader.QueryNativeRecordsAsync("customers", "id", 1, new[] { "id" }, 101, connection)).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.QueryNativeRecordsAsync("customers", "id", 1, new[] { "id" }, 5, connection)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute($"DROP DATABASE {_database}");
        }
    }
}

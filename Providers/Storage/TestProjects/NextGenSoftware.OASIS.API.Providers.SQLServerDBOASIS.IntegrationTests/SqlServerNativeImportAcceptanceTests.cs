#nullable enable
using Microsoft.Data.SqlClient;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS.IntegrationTests;

/// <summary>Against the disposable SQL Server of native-import-sqlserver.yml (sa on 127.0.0.1:11434).</summary>
[TestClass]
[DoNotParallelize]
public class SqlServerNativeImportAcceptanceTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_SQLSERVER_IMPORT_PASSWORD");

    private static async Task Execute(string database, string sql)
    {
        await using var connection = new SqlConnection(
            $"Server=127.0.0.1,11434;Database={database};User ID=sa;Password={Password};TrustServerCertificate=True;Pooling=False");
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    [TestMethod]
    public async Task ImportsAndQueriesAnotherApplicationsTables()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable SQL Server configured.");
        var database = "native_import_" + Guid.NewGuid().ToString("N");
        await Execute("master", $"CREATE DATABASE {database}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Execute(database,
                "CREATE TABLE customers (id int PRIMARY KEY, name nvarchar(50) NULL, balance decimal(20,4) NULL, joined datetime2 NULL, active bit, price money NULL, ref uniqueidentifier NULL);" +
                "INSERT INTO customers VALUES (1,N'Ada',1234567890123.4567,'2026-01-02T03:04:05',1,12.3400,'11111111-1111-1111-1111-111111111111')," +
                "(2,N'Ada ',NULL,NULL,0,NULL,NULL),(3,NULL,0,'2026-02-02T00:00:00',1,0,NULL),(10,N'😀x',5,'2025-01-01T00:00:00',0,1,NULL);" +
                "CREATE TABLE lines (code varchar(10), at datetime, qty bigint, PRIMARY KEY (code, at));" +
                "INSERT INTO lines VALUES ('a','2026-01-01T00:00:00.003',1),('a','2026-01-01T00:00:00.007',2),('b','2026-01-01T00:00:00',3);" +
                "CREATE TABLE loose (note nvarchar(10)); CREATE TABLE OASISHolons (id int PRIMARY KEY);");

            var reader = new SQLServerDBOASIS("Server=reader.invalid");
            var connection = new NativeConnection(new Dictionary<string, string>
            {
                ["host"] = "127.0.0.1", ["port"] = "11434", ["database"] = database, ["username"] = "sa",
                ["password"] = Password!, ["trustServerCertificate"] = "true"
            });

            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEquivalent(new[] { "customers", "lines" }, sources.Result.Select(source => source.Name).ToArray());

            foreach (var (table, expected) in new[] { ("customers", 4), ("lines", 3) })
            {
                var records = new List<NativeRecord>();
                string token = null!;
                do
                {
                    var page = await reader.ReadNativeRecordsAsync(table, token, 1, connection);
                    Assert.IsFalse(page.IsError, page.Message);
                    records.AddRange(page.Result.Records);
                    token = page.Result.ContinuationToken;
                    Assert.IsTrue(records.Count <= expected, "Paging repeated rows.");
                } while (token != null);
                Assert.AreEqual(expected, records.Select(record => record.NativeKey).Distinct().Count());
            }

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

            await Matches("1", F("name", Equal, "Ada"));                       // trailing space is significant
            await Matches("", F("name", Equal, "ada"));                        // ordinal, case sensitive
            await Matches("2,3,10", F("name", NotEqual, "Ada"));               // null counts as not equal
            await Matches("1,2", F("name", Equal, "Ad", NativeRecordFunction.StartsWith));
            await Matches("2", F("name", Equal, "a ", NativeRecordFunction.EndsWith));
            await Matches("10", F("name", Equal, "😀", NativeRecordFunction.Contains));
            await Matches("3", F("name", NotEqual, "a", NativeRecordFunction.Contains), F("id", CosmicQueryComparisonOperator.LessThan, 10));
            await Matches("1,10", F("name", Equal, 3L, NativeRecordFunction.Utf16Length));  // the emoji counts twice
            await Matches("2", F("balance", NotEqual, "x"));                   // a string only differs from a missing number
            await Matches("1,3", F("active", Equal, true));
            await Matches("3,10", F("id", CosmicQueryComparisonOperator.GreaterThan, 2));
            await Matches("1", F("ref", Equal, Guid.Parse("11111111-1111-1111-1111-111111111111")));
            await Matches("3", F("joined", CosmicQueryComparisonOperator.GreaterThan, new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc)));
            await Matches("", F("id", Equal, "1"));                            // a string literal never matches a number
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute("master", $"ALTER DATABASE {database} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {database}");
        }
    }
}

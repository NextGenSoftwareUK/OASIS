using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using Oracle.ManagedDataAccess.Client;

namespace NextGenSoftware.OASIS.API.Providers.OracleDBOASIS.IntegrationTests;

/// <summary>Virtual queries against a disposable Oracle Free (OASIS_ORACLE_NATIVE_IMPORT_PASSWORD, user appuser, 127.0.0.1:11521).</summary>
[TestClass]
[DoNotParallelize]
public class OracleVirtualQueryTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_ORACLE_NATIVE_IMPORT_PASSWORD");

    private NativeConnection Connection() => new()
    {
        ["host"] = "127.0.0.1", ["port"] = "11521", ["serviceName"] = "FREEPDB1", ["username"] = "appuser",
        ["password"] = Password!, ["protocol"] = "tcp"
    };

    [TestMethod]
    public async Task FiltersAnotherApplicationsTableInPlace()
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
            await Execute("CREATE TABLE PEOPLE (ID NUMBER(10,0) PRIMARY KEY, NAME VARCHAR2(40), AGE NUMBER(3,0), SCORE BINARY_DOUBLE, JOINED TIMESTAMP)");
            await Execute("INSERT INTO PEOPLE VALUES (1, 'Ada Lovelace', 36, 1.5, TIMESTAMP '2026-01-02 03:04:05')");
            await Execute("INSERT INTO PEOPLE VALUES (2, 'Alan Turing', 41, 2.5, TIMESTAMP '2026-02-02 03:04:05')");
            await Execute("INSERT INTO PEOPLE VALUES (3, NULL, NULL, NULL, NULL)");

            var reader = new OracleDBOASIS("User Id=reader;Password=unused;Data Source=reader.invalid/none");
            async Task<string> Ids(NativeRecordFilter filter)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("PEOPLE", new[] { filter }, new[] { "NAME" }, 100, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return string.Join(",", found.Result.Select(record => record.NativeKey));
            }
            NativeRecordFilter Filter(string field, object value, CosmicQueryComparisonOperator comparison = CosmicQueryComparisonOperator.Equal,
                NativeRecordFunction function = NativeRecordFunction.None) => new(field, comparison, value, function);

            Assert.AreEqual("[\"1\"]", await Ids(Filter("NAME", "Ada Lovelace")));
            Assert.AreEqual("[\"2\"],[\"3\"]", await Ids(Filter("NAME", "Ada Lovelace", CosmicQueryComparisonOperator.NotEqual)));
            Assert.AreEqual("[\"2\"]", await Ids(Filter("AGE", 40, CosmicQueryComparisonOperator.GreaterThan)));
            Assert.AreEqual("[\"1\"]", await Ids(Filter("SCORE", 2.0, CosmicQueryComparisonOperator.LessThan)));
            Assert.AreEqual("[\"2\"]", await Ids(Filter("JOINED", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), CosmicQueryComparisonOperator.GreaterThanOrEqual)));
            Assert.AreEqual("[\"1\"]", await Ids(Filter("NAME", "Love", function: NativeRecordFunction.Contains)));
            Assert.AreEqual("[\"2\"]", await Ids(Filter("NAME", "ing", function: NativeRecordFunction.EndsWith)));
            Assert.AreEqual("[\"2\"],[\"3\"]", await Ids(Filter("NAME", "Ada", CosmicQueryComparisonOperator.NotEqual, NativeRecordFunction.StartsWith)));
            Assert.AreEqual("", await Ids(Filter("NAME", "ada lovelace")));

            var unknown = await reader.QueryNativePredicateRecordsAsync("PEOPLE", new[] { Filter("MISSING", 1) }, new[] { "NAME" }, 5, Connection());
            Assert.AreEqual("NATIVE_QUERY_INVALID", unknown.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute("DROP TABLE PEOPLE PURGE");
        }
    }
}

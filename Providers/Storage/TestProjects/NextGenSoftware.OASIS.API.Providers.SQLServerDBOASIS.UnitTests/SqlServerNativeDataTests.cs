using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS.UnitTests;

[TestClass]
public class SqlServerNativeDataTests
{
    private static NativeConnection Connection(string key = null, string value = null)
    {
        var settings = new Dictionary<string, string> { ["host"] = "db.example", ["database"] = "shop", ["username"] = "u", ["password"] = "secret" };
        if (key != null) settings[key] = value;
        return new NativeConnection(settings);
    }

    private static SQLServerDBOASIS Reader() => new SQLServerDBOASIS("Server=reader.invalid");

    [TestMethod]
    public void DescribesTheServerWithoutCredentials()
        => Assert.AreEqual("sqlserver://db.example:1433/shop/dbo", Reader().DescribeNativeConnection(Connection()));

    [TestMethod]
    public async Task UnsafeConnectionsAreRefusedBeforeConnecting()
    {
        foreach (var connection in new[] { null, Connection("host", "(localdb)\\x"), Connection("host", "a,b"), Connection("database", "master"),
            Connection("schema", "sys"), Connection("port", "0"), Connection("extra", "1") })
        {
            var listed = await Reader().ListNativeDataSourcesAsync(connection);
            Assert.IsTrue(listed.IsError);
            var read = await Reader().ReadNativeRecordsAsync("orders", null, 5, connection);
            Assert.IsTrue(read.IsError);
            StringAssert.DoesNotMatch(read.Message ?? "", new System.Text.RegularExpressions.Regex("secret"));
        }
    }

    [TestMethod]
    public async Task UnboundedOrAnonymousQueriesAreInvalid()
    {
        var match = new[] { new KeyValuePair<string, object>("name", "a") };
        var noConnection = await Reader().QueryNativeRecordsAsync("orders", match, new[] { "name" }, 5);
        Assert.AreEqual("NATIVE_QUERY_INVALID", noConnection.ErrorCode);
        var tooMany = await Reader().QueryNativeRecordsAsync("orders", match, new[] { "name" }, 101, Connection());
        Assert.AreEqual("NATIVE_QUERY_INVALID", tooMany.ErrorCode);
    }
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.TablelandOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class TablelandNativeDataTests
{
    [TestMethod]
    public async Task ImportsNativeTableKeysAndVirtuallyProjectsOriginalApplicationRows()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("OASIS_TRACK4_TABLELAND"),
            "This test requires the isolated Tableland validator and Hardhat fixture.");
        var rpc = new Uri("http://127.0.0.1:8545");
        var validator = new Uri("http://127.0.0.1:8080/");
        const string developmentKey = "0x59c6995e998f97a5a0044966f0945389dc9e86dae88c7a8412f4603b6b78690d";
        var fixture = new TablelandConnection(rpc, validator, "0xe7f1725E7734CE288F8367e1Bb143E90bb3F0512",
            31337, developmentKey);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var table = await TablelandKeyValueBackend.CreateTableAsync(fixture, "track4_app", deadline.Token);
        using var writer = new TablelandKeyValueBackend(fixture, table);
        await writer.PutAsync("omega", "application-omega", deadline.Token);
        await writer.PutAsync("alpha", "application-alpha", deadline.Token);

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new TablelandNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = validator.AbsoluteUri,
                ["chainId"] = "31337",
                ["tableName"] = table,
                ["keyColumn"] = "k"
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(table, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(table, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("alpha", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(table, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("omega", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var projected = await reader.QueryNativeRecordsAsync(table, "k", "omega", ["v"], 1, connection, deadline.Token);
            Assert.IsFalse(projected.IsError, projected.Message);
            Assert.AreEqual("omega", projected.Result.Single().NativeKey);
            Assert.AreEqual("application-omega", projected.Result.Single().Fields["v"]);
            Assert.AreEqual("application-omega", await writer.GetAsync("omega", deadline.Token));
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}

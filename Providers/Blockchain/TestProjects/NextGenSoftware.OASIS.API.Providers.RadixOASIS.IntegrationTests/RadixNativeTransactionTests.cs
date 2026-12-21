using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.RadixOASIS.IntegrationTests;

[TestClass]
public class RadixNativeTransactionTests
{
    [TestMethod]
    public async Task ImportsCommittedStateVersionsAndProjectsTheNativeUserTransaction()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "committed-transactions";
        const string intent = "txid_rdx1hk7zz23pguthscnydvume4xakt29tzxesc00yyxcy42fk42j5kpsv00x79";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://mainnet.radixdlt.com/", ["network"] = "mainnet",
            ["fromStateVersion"] = "574843159", ["toStateVersion"] = "574843161"
        };
        var reader = new RadixNativeTransactionReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("574843159", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(next.IsError, next.Message);
        CollectionAssert.AreEqual(new[] { "574843160", "574843161" }, next.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "intentHash", intent, ["stateVersion", "feePaidXrd", "status"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var result = mapped.Result.Single();
        Assert.AreEqual("574843160", result.NativeKey);
        Assert.AreEqual(574843160L, result.Fields["stateVersion"]);
        Assert.AreEqual(0.75854478253m, result.Fields["feePaidXrd"]);
        Assert.AreEqual("CommittedSuccess", result.Fields["status"]);

        var wrongRange = new NativeConnection(connection) { ["fromStateVersion"] = "574843160" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, wrongRange)).IsError);
        var wrongNetwork = new NativeConnection(connection) { ["network"] = "stokenet" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongNetwork)).ErrorCode);
    }
}

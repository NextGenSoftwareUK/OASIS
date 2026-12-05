using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.BitcoinOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ZcashOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class ZcashNativeDataTests
{
    private const string Source = "confirmed-transactions";

    [TestMethod]
    public async Task ImportsRealRegtestTransactionsAndProjectsZatoshiAmounts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var txids = Required("OASIS_TRACK4_ZCASH_TXIDS").Split(',');
        Assert.AreEqual(2, txids.Length);
        Array.Sort(txids, StringComparer.Ordinal);
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "http://127.0.0.1:18232/", ["network"] = "regtest",
            ["username"] = Required("OASIS_TRACK4_ZCASH_USER"),
            ["password"] = Required("OASIS_TRACK4_ZCASH_PASSWORD"),
            ["txids"] = string.Join(",", txids)
        };

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new BitcoinNativeDataReader(ProviderType.ZcashOASIS);
            Assert.AreEqual(ProviderType.ZcashOASIS, reader.NativeDataProviderType);
            Assert.AreEqual("zcash:regtest", reader.DescribeNativeConnection(connection));
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(Source, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(Source, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(txids[0], first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(Source, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual(txids[1], second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var query = await reader.QueryNativeRecordsAsync(Source, "transactionId", txids[1],
                ["transparentOutputZatoshis", "confirmations", "version"], 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var record = query.Result.Single();
            Assert.AreEqual(txids[1], record.NativeKey);
            Assert.IsTrue((long)record.Fields["transparentOutputZatoshis"] > 0);
            Assert.IsTrue((long)record.Fields["confirmations"] > 0);
            Assert.IsTrue((long)record.Fields["version"] > 0);

            var wrong = new NativeConnection(connection) { ["network"] = "main" };
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrong)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException("Missing fixture environment variable " + name);
}

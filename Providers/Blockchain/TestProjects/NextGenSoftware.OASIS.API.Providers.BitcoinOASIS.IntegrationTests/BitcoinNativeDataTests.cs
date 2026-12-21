using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.BitcoinOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class BitcoinNativeDataTests
{
    [TestMethod]
    public async Task ImportsConfirmedNativeTransactionsAndVirtuallyProjectsTheirMinedBlock()
    {
        string Require(string variable) => Environment.GetEnvironmentVariable(variable)
            ?? throw new InvalidOperationException("Missing regtest fixture setting " + variable);
        var endpoint = Require("OASIS_TRACK4_BITCOIN_URL");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var fixture)
            && fixture.IsLoopback && fixture.Scheme == "http", "An isolated Bitcoin Core regtest node is required.");
        var input = Require("OASIS_TRACK4_BITCOIN_TXIDS");
        var expected = input.Split(',').Order(StringComparer.Ordinal).ToArray();
        Assert.AreEqual(2, expected.Length);
        var password = Require("OASIS_TRACK4_BITCOIN_PASSWORD");
        var block = Require("OASIS_TRACK4_BITCOIN_BLOCK");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            const string source = "confirmed-transactions";
            var reader = new BitcoinNativeDataReader();
            var connection = new NativeConnection
            {
                ["rpcUrl"] = endpoint, ["network"] = "regtest", ["txids"] = input, ["username"] = "oasis", ["password"] = password
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(source, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(expected[0], first.Result.Records.Single().NativeKey);
            var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            var transaction = second.Result.Records.Single();
            Assert.AreEqual(expected[1], transaction.NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);
            Assert.IsTrue((long)transaction.Fields["outputSatoshis"] > 0);
            var virtualRows = await reader.QueryNativeRecordsAsync(
                source, "transactionId", expected[1], ["blockHash", "confirmations"], 1, connection, deadline.Token);
            Assert.IsFalse(virtualRows.IsError, virtualRows.Message);
            Assert.AreEqual(expected[1], virtualRows.Result.Single().NativeKey);
            Assert.AreEqual(block, virtualRows.Result.Single().Fields["blockHash"]);
            Assert.AreEqual(1L, virtualRows.Result.Single().Fields["confirmations"]);

            var wrong = await reader.ListNativeDataSourcesAsync(
                new NativeConnection(connection) { ["network"] = "main" }, deadline.Token);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", wrong.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}

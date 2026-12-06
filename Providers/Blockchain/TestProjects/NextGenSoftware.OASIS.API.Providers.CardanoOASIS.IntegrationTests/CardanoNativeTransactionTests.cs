using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CardanoOASIS.IntegrationTests;

[TestClass]
public class CardanoNativeTransactionTests
{
    [TestMethod]
    public async Task ImportsConfirmedCardanoTransactionsAndProjectsAtomicLedgerAmounts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "confirmed-transactions";
        const string firstHash = "0a18d4e34864ddce5f7da02c56476d9fcefb95ef26889319949f7f9b08e07ef5";
        const string secondHash = "3adbf25eb2ea99fcecc1c8fc762307670f2fb5c86596bdd00248dadfb1ed944b";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://api.koios.rest/api/v1/", ["networkMagic"] = "764824073",
            ["transactionHashes"] = secondHash + "," + firstHash
        };
        var reader = new CardanoNativeTransactionReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstHash, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondHash, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "feeLovelace", 558077L,
            ["blockHeight", "outputLovelace", "feeLovelace"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var tx = mapped.Result.Single();
        Assert.AreEqual(secondHash, tx.NativeKey);
        Assert.AreEqual(14288682L, tx.Fields["blockHeight"]);
        Assert.AreEqual(82449106L, tx.Fields["outputLovelace"]);
        Assert.AreEqual(558077L, tx.Fields["feeLovelace"]);

        var changed = new NativeConnection(connection) { ["transactionHashes"] = firstHash };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        var wrongNetwork = new NativeConnection(connection) { ["networkMagic"] = "1" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongNetwork)).ErrorCode);
    }
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.StarknetOASIS.IntegrationTests;

[TestClass]
public class StarknetNativeReceiptTests
{
    [TestMethod]
    public async Task ImportsL1SettledReceiptsAndProjectsFeesAndEventCounts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "l1-settled-transactions";
        const string firstHash = "0x350dca0b393039982011e59bc4c6be9ea23518468b9c090c36f95e678055ac4";
        const string secondHash = "0x38e2238af2881e48e41ead1407a48c5ff9df594f822f8e874b9f7b190b0ea16";
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "https://starknet-rpc.publicnode.com/", ["chainId"] = "0x534e5f4d41494e",
            ["transactionHashes"] = secondHash + "," + firstHash
        };
        var reader = new StarknetNativeReceiptReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "eventCount", 8L,
            ["feeAtomic", "feeUnit", "blockNumber", "executionStatus"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var tx = mapped.Result.Single();
        Assert.AreEqual(secondHash, tx.NativeKey);
        Assert.AreEqual("2493834618599465", tx.Fields["feeAtomic"]);
        Assert.AreEqual("FRI", tx.Fields["feeUnit"]);
        Assert.AreEqual(1400000L, tx.Fields["blockNumber"]);
        Assert.AreEqual("SUCCEEDED", tx.Fields["executionStatus"]);

        var changed = new NativeConnection(connection) { ["transactionHashes"] = firstHash };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        var wrongNetwork = new NativeConnection(connection) { ["chainId"] = "0x534e5f5345504f4c4941" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongNetwork)).ErrorCode);
    }
}

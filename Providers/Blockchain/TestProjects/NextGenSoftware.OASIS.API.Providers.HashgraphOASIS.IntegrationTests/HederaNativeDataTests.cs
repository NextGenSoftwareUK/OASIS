using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.HashgraphOASIS.IntegrationTests;

[TestClass]
public class HederaNativeDataTests
{
    [TestMethod]
    public async Task ImportsExactHederaTransactionIntervalAndVirtuallyProjectsConsensusRecords()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string firstTimestamp = "1796452249.991006104";
        const string middleTimestamp = "1796452389.289055689";
        const string lastTimestamp = "1796452566.790684035";
        const string firstHash = "vs/3uZ4JvQw/YaHqcJ63aBn9jcQ1MBxh6ejYBab3p1KSD713fsX9JufRBlh8bMzp";
        const string lastHash = "iwZ1lBZtI5u67wImC4I/R3sATu/4vrrnUiyqV80EKevTw9O6muHwr47OkAWxJjsM";
        const string source = "account-transactions";
        var reader = new HederaNativeDataReader();
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://mainnet-public.mirrornode.hedera.com/",
            ["accountId"] = "0.0.3",
            ["fromTimestamp"] = firstTimestamp,
            ["toTimestamp"] = lastTimestamp
        };
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 2, connection);
        Assert.IsFalse(first.IsError, first.Message);
        CollectionAssert.AreEqual(new[] { firstTimestamp, middleTimestamp }, first.Result.Records.Select(record => record.NativeKey).ToArray());
        Assert.AreEqual(firstHash, first.Result.Records[0].Fields["transaction_hash"]);
        Assert.AreEqual(middleTimestamp, first.Result.ContinuationToken);

        var last = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(last.IsError, last.Message);
        Assert.AreEqual(lastTimestamp, last.Result.Records.Single().NativeKey);
        Assert.IsNull(last.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "consensus_timestamp", lastTimestamp,
            ["transaction_hash", "result"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual(lastTimestamp, match.NativeKey);
        Assert.AreEqual(lastHash, match.Fields["transaction_hash"]);
        Assert.AreEqual("SUCCESS", match.Fields["result"]);

        var refusal = await reader.ReadNativeRecordsAsync(source, "1796452249.991006103", 1, connection);
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", refusal.ErrorCode);
    }
}

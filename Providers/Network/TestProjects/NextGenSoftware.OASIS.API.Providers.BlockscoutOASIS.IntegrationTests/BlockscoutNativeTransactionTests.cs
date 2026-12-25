using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS.IntegrationTests;

[TestClass]
public class BlockscoutNativeTransactionTests
{
    [TestMethod]
    public async Task ImportsExactIndexedTransactionsAndProjectsLosslessValues()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "indexed-transactions";
        const string firstId = "0x5d6dabdb7bc8ad76a3c0fd5012761e6353d3d9a950f1d8bb2fa58f07c4bc6021";
        const string secondId = "0xb73f25cb1ec9ba4ff03c5c528de52102ba2c63588e45019ae33245ef3c47f582";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://api.blockscout.com/1/",
            ["apiKey"] = Environment.GetEnvironmentVariable("OASIS_BLOCKSCOUT_API_KEY")
                ?? throw new AssertFailedException("Required environment variable OASIS_BLOCKSCOUT_API_KEY is not set."),
            ["transactionHashes"] = secondId + "," + firstId
        };
        var reader = new BlockscoutNativeTransactionReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(secondId, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "gasUsed", 1360855L,
            ["blockNumber", "feeWei", "valueWei", "succeeded"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(26458149L, row.Fields["blockNumber"]);
        Assert.AreEqual("1328649813917870", row.Fields["feeWei"]);
        Assert.AreEqual("0", row.Fields["valueWei"]);
        Assert.AreEqual(true, row.Fields["succeeded"]);
        Assert.IsFalse(row.Fields.ContainsKey("transactionJson"));

        var otherSelection = new NativeConnection(connection) { ["transactionHashes"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}

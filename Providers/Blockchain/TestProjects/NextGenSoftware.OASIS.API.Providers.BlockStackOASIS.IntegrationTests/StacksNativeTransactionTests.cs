using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.BlockStackOASIS.IntegrationTests;

[TestClass]
public class StacksNativeTransactionTests
{
    [TestMethod]
    public async Task ImportsExactCanonicalStacksTransactionsAndProjectsTypedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "indexed-transactions";
        const string firstId = "0x3abf7fc699889427ea06c8b025c26d3b41993cdb4dcea19852a39b291c1d8b3c";
        const string secondId = "0x9e3f4df3a5dd4a34efd33e7dbfa79503537afa0b79e70fff45d55c349f36f5ea";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://api.hiro.so/",
            ["transactionHashes"] = secondId + "," + firstId
        };
        var reader = new StacksNativeTransactionReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "feeMicroStx", "180",
            ["blockHeight", "bitcoinBlockHeight", "transactionType", "status"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(9651598L, row.Fields["blockHeight"]);
        Assert.AreEqual(978827L, row.Fields["bitcoinBlockHeight"]);
        Assert.AreEqual("token_transfer", row.Fields["transactionType"]);
        Assert.AreEqual("success", row.Fields["status"]);
        Assert.IsFalse(row.Fields.ContainsKey("transactionJson"));

        var otherSelection = new NativeConnection(connection) { ["transactionHashes"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}

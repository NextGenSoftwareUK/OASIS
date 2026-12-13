using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

[TestClass]
public sealed class InkNativeBlockImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    [DataRow(ProviderType.GelatoNetworkOASIS, "gelato-ink-finalized-blocks", "https://rpc-gel.inkonchain.com/")]
    [DataRow(ProviderType.TenderlyOASIS, "tenderly-ink-finalized-blocks", "https://rpc-ten.inkonchain.com/")]
    public async Task ImportsExactFinalizedInkBlocks(ProviderType provider, string source, string endpoint)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string firstHash = "0xf82aae41d3ac131ddac7340f96217078599392827accb5f6d793c387263ba94b";
        const string secondHash = "0x86795a3a8e2d6518992414deffd4bb3ac423e485747f9dd1a1e32984533ae1a7";
        var connection = For("1000001,1000000");
        var reader = new InkNativeBlockReader(provider);
        Assert.AreEqual(endpoint, reader.DescribeNativeConnection(connection));

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var firstRecord = first.Result.Records.Single();
        Assert.AreEqual("1000000", firstRecord.NativeKey);
        Assert.AreEqual(firstHash, firstRecord.Fields["InkBlockHash"]);
        Assert.AreEqual(57073L, firstRecord.Fields["InkChainId"]);

        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondHash, second.Result.Records.Single().Fields["InkBlockHash"]);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "InkBlockNumber", 1000001L,
            ["InkParentHash", "InkTransactionCount"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual("1000001", row.NativeKey);
        Assert.AreEqual(firstHash, row.Fields["InkParentHash"]);
        Assert.AreEqual(1L, row.Fields["InkTransactionCount"]);
        Assert.IsFalse(row.Fields.ContainsKey("InkBlockNumber"));

        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1,
            For("1000000,1000002"))).IsError);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, For("9223372036854775807"))).IsError);
    }

    private static NativeConnection For(string heights) => new() { ["heights"] = heights };
}

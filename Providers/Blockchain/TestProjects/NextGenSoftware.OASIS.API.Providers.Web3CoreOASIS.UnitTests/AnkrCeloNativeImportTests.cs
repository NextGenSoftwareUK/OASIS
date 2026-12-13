using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

[TestClass]
public sealed class AnkrCeloNativeImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsExactFinalizedBlocks()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string prefix = "Celo";
        const string source = "ankr-celo-finalized-blocks";
        const string endpoint = "https://rpc.ankr.com/celo";
        const long chainId = 42220;
        const long firstHeight = 85000000;
        const long secondHeight = 85000001;
        const string firstHash = "0xe62a27faead1b293986fea1263f3a173136ae45f052917ada437172f961cb681";
        const string secondHash = "0x910063e1efb9c2a1f2cec2001ec0d6bcd74c1e266a1861ba492fbf64d6540d6b";
        var connection = For($"{secondHeight},{firstHeight}");
        var reader = new EvmNativeBlockMetadataReader(ProviderType.AnkrOASIS);
        Assert.AreEqual(endpoint, reader.DescribeNativeConnection(connection));

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var firstRecord = first.Result.Records.Single();
        Assert.AreEqual($"{firstHeight}", firstRecord.NativeKey);
        Assert.AreEqual(firstHash, firstRecord.Fields[prefix + "BlockHash"]);
        Assert.AreEqual(chainId, firstRecord.Fields[prefix + "ChainId"]);

        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondHash, second.Result.Records.Single().Fields[prefix + "BlockHash"]);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, prefix + "BlockNumber", secondHeight,
            [prefix + "ParentHash", prefix + "TransactionCount"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual($"{secondHeight}", row.NativeKey);
        Assert.AreEqual(firstHash, row.Fields[prefix + "ParentHash"]);
        Assert.AreEqual(6L, row.Fields[prefix + "TransactionCount"]);
        Assert.IsFalse(row.Fields.ContainsKey(prefix + "BlockNumber"));

        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1,
            For($"{firstHeight},{secondHeight + 1}"))).IsError);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, For("9223372036854775807"))).IsError);
    }

    private static NativeConnection For(string heights) => new() { ["heights"] = heights };
}

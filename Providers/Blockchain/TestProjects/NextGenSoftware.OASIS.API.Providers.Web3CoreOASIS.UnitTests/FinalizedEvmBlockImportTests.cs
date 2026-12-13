using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

[TestClass]
public sealed class FinalizedEvmBlockImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    [DataRow(ProviderType.GelatoNetworkOASIS, "gelato-ink-finalized-blocks", "https://rpc-gel.inkonchain.com/")]
    [DataRow(ProviderType.TenderlyOASIS, "tenderly-ink-finalized-blocks", "https://rpc-ten.inkonchain.com/")]
    [DataRow(ProviderType.RitualOASIS, "ritual-finalized-blocks", "https://rpc.ritualfoundation.org/")]
    public async Task ImportsExactFinalizedBlocks(ProviderType provider, string source, string endpoint)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string inkFirstHash = "0xf82aae41d3ac131ddac7340f96217078599392827accb5f6d793c387263ba94b";
        const string inkSecondHash = "0x86795a3a8e2d6518992414deffd4bb3ac423e485747f9dd1a1e32984533ae1a7";
        var ritual = provider == ProviderType.RitualOASIS;
        var prefix = ritual ? "Ritual" : "Ink";
        var chainId = ritual ? 784L : 57073L;
        var firstHeight = ritual ? 4096L : 1000000L;
        var secondHeight = firstHeight + 1;
        var firstHash = ritual ? "0x36eebc07d6a79fa4cdd70c48b8cddf831a65ffdec2bc9afb00627f4946252e1c" : inkFirstHash;
        var secondHash = ritual ? "0x9f0bfb3333a500c3997b3689bc20c83761ea09d3cd8d1998f1d3b036978b4832" : inkSecondHash;
        var connection = For($"{secondHeight},{firstHeight}");
        var reader = new EvmNativeBlockMetadataReader(provider);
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
        Assert.AreEqual(1L, row.Fields[prefix + "TransactionCount"]);
        Assert.IsFalse(row.Fields.ContainsKey(prefix + "BlockNumber"));

        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1,
            For($"{firstHeight},{secondHeight + 1}"))).IsError);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, For("9223372036854775807"))).IsError);
    }

    private static NativeConnection For(string heights) => new() { ["heights"] = heights };
}

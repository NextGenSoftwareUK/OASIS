using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.AlchemyOASIS.UnitTests;

[TestClass]
public sealed class AlchemyNativeNftImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsCallerNftsAndProjectsTheExactContractAndToken()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "alchemy-ethereum-erc721";
        const string wow = "0xe785e82358879f061bc3dcac6f0444462d4b5330";
        const string kittens = "0x06012c8cf97bead5deae237070f9587f8e7a266d";
        var reader = new AlchemyNativeNftReader();
        var connection = new NativeConnection { ["contractAddress"] = wow, ["tokenIds"] = "45,044" };
        var listed = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(listed.IsError, listed.Message);
        Assert.AreEqual(source, listed.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(wow + ":44", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(wow + ":45", second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "AlchemyNftTokenId", "44",
            ["AlchemyNftSymbol", "AlchemyNftContractAddress"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var result = projected.Result.Single();
        Assert.AreEqual(wow + ":44", result.NativeKey);
        Assert.AreEqual("WOW", result.Fields["AlchemyNftSymbol"]);
        Assert.AreEqual(wow, result.Fields["AlchemyNftContractAddress"]);
        Assert.IsFalse(result.Fields.ContainsKey("AlchemyNftTokenId"));

        var other = new NativeConnection { ["contractAddress"] = kittens, ["tokenIds"] = "1", ["apiKey"] = "demo" };
        var otherRecord = await reader.ReadNativeRecordsAsync(source, null, 1, other);
        Assert.IsFalse(otherRecord.IsError, otherRecord.Message);
        Assert.AreEqual(kittens + ":1", otherRecord.Result.Records.Single().NativeKey);
        Assert.AreEqual("CK", otherRecord.Result.Records.Single().Fields["AlchemyNftSymbol"]);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, other)).IsError);

        var invalid = new NativeConnection(connection) { ["tokenIds"] = "44,044" };
        Assert.IsTrue((await reader.ListNativeDataSourcesAsync(invalid)).IsError);
    }
}

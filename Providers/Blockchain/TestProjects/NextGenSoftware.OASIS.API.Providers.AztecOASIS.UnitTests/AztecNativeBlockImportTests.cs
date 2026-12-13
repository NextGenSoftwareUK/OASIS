using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS.UnitTests;

[TestClass]
public sealed class AztecNativeBlockImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsFinalizedAztecBlocksAndProjectsFirstBlockIdentity()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "aztec-testnet-blocks";
        var connection = new NativeConnection { ["heights"] = "2,1" };
        var reader = new AztecNativeBlockReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        var secondBlock = next.Result.Records.Single();
        Assert.AreEqual("2", secondBlock.NativeKey);
        Assert.AreEqual("0x1b1a3f1fe79b60a723e090197a2db5c3ba5be6fa477c547c607fca027a5df1da",
            secondBlock.Fields["AztecBlockHash"]);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "AztecBlockHeight", "1", ["AztecBlockHash", "AztecTimestampUnix"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual("1", header.NativeKey);
        Assert.AreEqual("0x05dee366ced2a6b3c60d95043bb18fdf1abb2e2047833f24fdc23c5b1fb8f554", header.Fields["AztecBlockHash"]);
        Assert.IsTrue((long)header.Fields["AztecTimestampUnix"] > 0);
        Assert.IsFalse(header.Fields.ContainsKey("AztecBlockHeight"));

        var future = new NativeConnection { ["heights"] = uint.MaxValue.ToString() };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, future)).IsError);

        var changed = new NativeConnection(connection) { ["heights"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SubqueryOASIS.UnitTests;

[TestClass]
public sealed class SubqueryNativeDictionaryImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsIndexedArbitrumTransferHeightsAndPreservesEmptyMatches()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "subquery/arbitrum/transfer-block";
        var connection = new NativeConnection { ["heights"] = "400000002,400000001,400000000" };
        var reader = new SubqueryNativeDictionaryReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("400000000", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual("400000002", second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "SubqueryBlockHeight", "400000002",
            ["SubqueryTopic0", "SubqueryReportedGenesisHash"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var row = projected.Result.Single();
        Assert.AreEqual("400000002", row.NativeKey);
        Assert.AreEqual(SubqueryDictionaryBlockQuerySource.TransferTopic, row.Fields["SubqueryTopic0"]);
        Assert.AreEqual(SubqueryDictionaryBlockQuerySource.ReportedGenesis, row.Fields["SubqueryReportedGenesisHash"]);
        Assert.IsFalse(row.Fields.ContainsKey("SubqueryBlockHeight"));

        var empty = new NativeConnection { ["heights"] = "400000001" };
        var none = await reader.ReadNativeRecordsAsync(source, null, 1, empty);
        Assert.IsFalse(none.IsError, none.Message);
        Assert.AreEqual(0, none.Result.Records.Count);
        Assert.IsNull(none.Result.ContinuationToken);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, empty)).IsError);
    }
}

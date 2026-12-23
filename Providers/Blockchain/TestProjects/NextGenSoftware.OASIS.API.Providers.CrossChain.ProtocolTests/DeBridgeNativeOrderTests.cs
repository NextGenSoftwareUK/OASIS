using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.deBridgeOASIS;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CrossChain.ProtocolTests.IntegrationTests;

[TestClass]
public class DeBridgeNativeOrderTests
{
    // LiveNetwork: reads the real public API and is only run on GitHub Actions (GITHUB_ACTIONS=true).
    [TestMethod, TestCategory("LiveNetwork")]
    public async Task ImportsExactDlnOrdersAndProjectsLosslessTokenAmounts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "orders";
        const string firstId = "0x04875014732c794e8f54ed6fbc678cd6de5c622606c2a1df87647becb837faa4";
        const string secondId = "0x28bb376b9176e55fd43597c7709f774463b66d20b60fe27e71f4b33507698f0c";
        var connection = new NativeConnection
        {
            ["orderIds"] = secondId + "," + firstId
        };
        var reader = new DeBridgeNativeOrderReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "takeAmountAtomic", "62855866",
            ["sourceChainId", "destinationChainId", "giveAmountAtomic", "takeDecimals", "createdAtUnixSeconds"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(4663L, row.Fields["sourceChainId"]);
        Assert.AreEqual(43114L, row.Fields["destinationChainId"]);
        Assert.AreEqual("63016985", row.Fields["giveAmountAtomic"]);
        Assert.AreEqual(6L, row.Fields["takeDecimals"]);
        Assert.AreEqual(1796467256L, row.Fields["createdAtUnixSeconds"]);
        Assert.IsFalse(row.Fields.ContainsKey("orderJson"));

        var otherSelection = new NativeConnection(connection) { ["orderIds"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}

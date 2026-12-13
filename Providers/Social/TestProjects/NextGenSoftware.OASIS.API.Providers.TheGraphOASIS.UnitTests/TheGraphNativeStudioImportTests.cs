using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.TheGraphOASIS.UnitTests;

[TestClass]
public sealed class TheGraphNativeStudioImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsReviewedStudioDeploymentsAndProjectsVerifiedIndexStatus()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "the-graph-studio-index-status";
        const string arbitrum = "adexto-arbitrum";
        var connection = new NativeConnection { ["deployments"] = "klerosboard-mainnet,adexto-arbitrum,klerosboard-gnosis" };
        var reader = new TheGraphNativeStudioStatusReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(arbitrum, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var other = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(other.IsError, other.Message);
        CollectionAssert.AreEqual(new[] { "klerosboard-gnosis", "klerosboard-mainnet" },
            other.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(other.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "GraphNetwork", "arbitrum-one",
            ["GraphDeployment", "GraphIndexedBlockHash", "GraphIndexedBlockTimestamp"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var status = projected.Result.Single();
        Assert.AreEqual(arbitrum, status.NativeKey);
        Assert.AreEqual("QmYpYjRUayUUBmiJpciHa4zgE91fonUVhdEg2gaTehvMo9", status.Fields["GraphDeployment"]);
        Assert.AreEqual(66, ((string)status.Fields["GraphIndexedBlockHash"]).Length);
        Assert.IsTrue((long)status.Fields["GraphIndexedBlockTimestamp"] > 0);
        Assert.IsFalse(status.Fields.ContainsKey("GraphNetwork"));

        var changed = new NativeConnection(connection) { ["deployments"] = arbitrum };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        var unknown = new NativeConnection { ["deployments"] = "unknown-subgraph" };
        Assert.IsTrue((await reader.ListNativeDataSourcesAsync(unknown)).IsError);
    }
}

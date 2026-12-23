using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CivicOASIS.UnitTests;

[TestClass]
public sealed class CivicNativeGatewayNetworkTests
{
    [TestMethod]
    public async Task ImportsReviewedGatewayNetworksAndProjectsFinalizedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "civic/polygon/network";
        var connection = new NativeConnection { ["networkIds"] = "4,10,1" };
        var reader = new CivicNativeGatewayNetworkReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(next.IsError, next.Message);
        CollectionAssert.AreEqual(new[] { "10", "4" },
            next.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "CivicNetworkId", "1", ["CivicBlockHash", "CivicGatewayToken"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual("1", header.NativeKey);
        Assert.AreEqual(66, ((string)header.Fields["CivicBlockHash"]).Length);
        Assert.AreEqual(CivicNetworkQuerySource.GatewayToken, header.Fields["CivicGatewayToken"]);
        Assert.IsFalse(header.Fields.ContainsKey("CivicNetworkId"));

        var changed = new NativeConnection(connection) { ["networkIds"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

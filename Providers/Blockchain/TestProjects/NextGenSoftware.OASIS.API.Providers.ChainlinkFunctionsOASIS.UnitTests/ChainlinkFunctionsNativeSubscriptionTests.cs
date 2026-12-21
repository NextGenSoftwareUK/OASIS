using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS.UnitTests;

[TestClass]
public sealed class ChainlinkFunctionsNativeSubscriptionTests
{
    [TestMethod]
    public async Task ImportsLegacySubscriptionsAndProjectsCanonicalBlockMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "chainlink-functions/ethereum-subscriptions";
        var connection = new NativeConnection { ["subscriptionIds"] = "2,1" };
        var reader = new ChainlinkFunctionsNativeSubscriptionReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("2", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "ChainlinkFunctionsSubscriptionId", "1", ["ChainlinkFunctionsRouter", "ChainlinkFunctionsConsumerCount", "ChainlinkFunctionsFinalizedBlock"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var subscription = query.Result.Single();
        Assert.AreEqual("1", subscription.NativeKey);
        Assert.AreEqual(ChainlinkFunctionsOASIS.MainnetRouter, subscription.Fields["ChainlinkFunctionsRouter"]);
        Assert.IsTrue((int)subscription.Fields["ChainlinkFunctionsConsumerCount"] >= 0);
        Assert.AreEqual(66, ((string)subscription.Fields["ChainlinkFunctionsFinalizedBlock"]).Length);
        Assert.IsFalse(subscription.Fields.ContainsKey("ChainlinkFunctionsSubscriptionId"));

        var changed = new NativeConnection(connection) { ["subscriptionIds"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

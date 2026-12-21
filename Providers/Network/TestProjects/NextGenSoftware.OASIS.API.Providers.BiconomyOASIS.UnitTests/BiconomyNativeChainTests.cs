using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.BiconomyOASIS.UnitTests;

[TestClass]
public sealed class BiconomyNativeChainTests
{
    [TestMethod]
    public async Task ImportsExactMeeChainsAndProjectsChainIdentifiers()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "biconomy-chains";
        var connection = new NativeConnection { ["chainIds"] = "10,1" };
        var reader = new BiconomyNativeChainReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("10", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "BiconomyChainId", "1", ["BiconomyChainId"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var chain = query.Result.Single();
        Assert.AreEqual("1", chain.NativeKey);
        Assert.AreEqual("1", chain.Fields["BiconomyChainId"]);
        Assert.IsFalse(chain.Fields.ContainsKey("name"));

        var changed = new NativeConnection(connection) { ["chainIds"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

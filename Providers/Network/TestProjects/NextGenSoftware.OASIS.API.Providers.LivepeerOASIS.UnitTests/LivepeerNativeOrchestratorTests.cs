using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.LivepeerOASIS.UnitTests;

[TestClass]
public sealed class LivepeerNativeOrchestratorTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsSelectedOrchestratorsAndProjectsFinalizedStatus()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "livepeer-bonding-manager/arbitrum-one";
        const string firstAddress = "0x4f4758f7167b18e1f5b3c1a7575e3eb584894dbc";
        const string secondAddress = "0x525419ff5707190389bfb5c87c375d710f5fcb0e";
        const string thirdAddress = "0xac2e50c8f7ac0f82923a7df9d9903f6ec4741919";
        var connection = new NativeConnection
        {
            ["orchestratorAddresses"] = string.Join(",", secondAddress, thirdAddress, firstAddress.ToUpperInvariant())
        };
        var reader = new LivepeerNativeOrchestratorReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstAddress, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(next.IsError, next.Message);
        CollectionAssert.AreEqual(new[] { secondAddress, thirdAddress },
            next.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "LivepeerOrchestratorAddress", firstAddress, ["LivepeerArbitrumBlockHash", "LivepeerOrchestratorActive"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual(firstAddress, header.NativeKey);
        Assert.AreEqual(66, ((string)header.Fields["LivepeerArbitrumBlockHash"]).Length);
        Assert.IsInstanceOfType<bool>(header.Fields["LivepeerOrchestratorActive"]);
        Assert.IsFalse(header.Fields.ContainsKey("LivepeerOrchestratorAddress"));

        var changed = new NativeConnection(connection) { ["orchestratorAddresses"] = firstAddress };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.WorldIDOASIS.UnitTests;

[TestClass]
public sealed class WorldIdNativeComponentTests
{
    [TestMethod]
    public async Task ImportsReviewedComponentsAndProjectsProtocolFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = WorldIdNativeComponentReader.Source;
        var connection = new NativeConnection { ["components"] = "verifier,registry" };
        var reader = new WorldIdNativeComponentReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("registry", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("verifier", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "name", "registry", ["WorldIdChainId", "WorldIdTreeDepth", "WorldIdBlockHash"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var component = query.Result.Single();
        Assert.AreEqual("registry", component.NativeKey);
        Assert.AreEqual(480, component.Fields["WorldIdChainId"]);
        Assert.IsTrue((long)component.Fields["WorldIdTreeDepth"] > 0);
        Assert.AreEqual(66, ((string)component.Fields["WorldIdBlockHash"]).Length);
        Assert.IsFalse(component.Fields.ContainsKey("WorldIdCurrentRoot"));

        var changed = new NativeConnection(connection) { ["components"] = "registry" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

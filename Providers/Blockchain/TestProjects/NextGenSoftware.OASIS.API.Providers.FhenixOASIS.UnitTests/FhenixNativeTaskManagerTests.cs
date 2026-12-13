using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.FhenixOASIS.UnitTests;

[TestClass]
public sealed class FhenixNativeTaskManagerTests
{
    [TestMethod]
    public async Task ImportsDeploymentConfigurationAndProjectsFinalizedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "fhenix-cofhe-task-managers";
        var connection = new NativeConnection { ["chainIds"] = "84532,11155111,1" };
        var reader = new FhenixNativeTaskManagerReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(next.IsError, next.Message);
        CollectionAssert.AreEqual(new[] { "11155111", "84532" },
            next.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "FhenixChainId", "1", ["FhenixFinalizedBlockHash", "FhenixTaskManagerAddress"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual("1", header.NativeKey);
        Assert.AreEqual(66, ((string)header.Fields["FhenixFinalizedBlockHash"]).Length);
        Assert.AreEqual(42, ((string)header.Fields["FhenixTaskManagerAddress"]).Length);
        Assert.IsFalse(header.Fields.ContainsKey("FhenixChainId"));

        var changed = new NativeConnection(connection) { ["chainIds"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

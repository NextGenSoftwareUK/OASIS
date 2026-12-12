using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.GUNOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class GunNativeGraphTests
{
    [TestMethod]
    public async Task ImportsNativeGraphNodesAndProjectsTypedGraphFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "graph-nodes";
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await VerifyGraphAsync(source);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = null;
        }
    }

    private static async Task VerifyGraphAsync(string source)
    {
        const string firstId = "oasis-ci/alpha";
        const string secondId = "oasis-ci/beta";
        var connection = new NativeConnection
        {
            ["relayUrl"] = Environment.GetEnvironmentVariable("OASIS_GUN_GRAPH_RELAY") ??
                throw new InvalidOperationException("The real GUN graph fixture is required."),
            ["souls"] = secondId + "," + firstId
        };
        var reader = new GunNativeGraphReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "node.active", true,
            ["node.name", "node.amount", "node.active", "node.parent"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual("beta", row.Fields["node.name"]);
        Assert.AreEqual(17L, row.Fields["node.amount"]);
        Assert.AreEqual(true, row.Fields["node.active"]);
        Assert.AreEqual(firstId, row.Fields["node.parent"]);
        Assert.IsFalse(row.Fields.ContainsKey("graphJson"));

        var otherSelection = new NativeConnection(connection) { ["souls"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
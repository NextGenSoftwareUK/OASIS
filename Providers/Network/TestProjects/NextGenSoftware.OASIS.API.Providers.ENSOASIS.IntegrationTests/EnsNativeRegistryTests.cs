using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ENSOASIS.IntegrationTests;

[TestClass]
public class EnsNativeRegistryTests
{
    [TestMethod]
    public async Task ImportsExactEnsRegistryRecordsAtFixedFinalizedHeight()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "registry-records";
        const string firstId = "ens.eth";
        const string secondId = "eth";
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "https://ethereum-rpc.publicnode.com/", ["blockHeight"] = "26563388", ["names"] = secondId + "," + firstId
        };
        var reader = new EnsNativeRegistryReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "name", secondId,
            ["node", "owner", "resolver", "ttlSeconds", "blockHeight", "blockHash"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual("0x93cdeb708b7545dc668eb9280176169d1c33cfd8ed6f04690a0bcc88a93fc4ae", row.Fields["node"]);
        Assert.AreEqual("0x57f1887a8bf19b14fc0df6fd9b2acc9af147ea85", row.Fields["owner"]);
        Assert.AreEqual("0x3071ad643ce4ed8b3d67b289845b45db82b068a4", row.Fields["resolver"]);
        Assert.AreEqual("0", row.Fields["ttlSeconds"]);
        Assert.AreEqual(26563388L, row.Fields["blockHeight"]);
        Assert.AreEqual("0xb6cc5139528f1f6a640170d4d6f5b29adc9e230835ef423969162703ed59ec0d", row.Fields["blockHash"]);

        var otherSelection = new NativeConnection(connection) { ["names"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}

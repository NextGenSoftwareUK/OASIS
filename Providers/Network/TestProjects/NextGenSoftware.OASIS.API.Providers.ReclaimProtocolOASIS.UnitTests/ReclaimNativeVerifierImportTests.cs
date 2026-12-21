using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ReclaimProtocolOASIS.UnitTests;

[TestClass]
public sealed class ReclaimNativeVerifierImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsReviewedVerifiersAndProjectsFinalizedEpochMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "reclaim-verifier";
        var connection = new NativeConnection { ["networks"] = "polygon,BASE,arbitrum" };
        var reader = new ReclaimNativeVerifierReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("arbitrum", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var rest = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(rest.IsError, rest.Message);
        CollectionAssert.AreEqual(new[] { "base", "polygon" }, rest.Result.Records.Select(row => row.NativeKey).ToArray());
        CollectionAssert.AreEqual(new[] { "0x2105", "0x89" },
            rest.Result.Records.Select(row => (string)row.Fields["ReclaimEvmChainId"]).ToArray());
        Assert.IsNull(rest.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "ReclaimEvmChainId", "0x2105",
            ["ReclaimVerifier", "ReclaimBlockHash", "ReclaimCurrentEpoch"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var baseRow = projected.Result.Single();
        Assert.AreEqual("base", baseRow.NativeKey);
        Assert.AreEqual("0x8cdc031d5b7f148ab0435028b16c682c469cefc3", baseRow.Fields["ReclaimVerifier"]);
        Assert.AreEqual(66, ((string)baseRow.Fields["ReclaimBlockHash"]).Length);
        Assert.IsInstanceOfType<long>(baseRow.Fields["ReclaimCurrentEpoch"]);
        Assert.IsFalse(baseRow.Fields.ContainsKey("ReclaimEvmChainId"));

        var changed = new NativeConnection(connection) { ["networks"] = "base" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        var unsupported = new NativeConnection(connection) { ["networks"] = "ethereum" };
        Assert.IsTrue((await reader.ListNativeDataSourcesAsync(unsupported)).IsError);
    }
}

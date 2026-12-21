using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.TheSandboxOASIS.UnitTests;

[TestClass]
public sealed class SandboxNativeContractTests
{
    [TestMethod]
    public async Task ImportsReviewedPolygonDeploymentsAndProjectsTokenMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = SandboxNativeContractReader.Source;
        var connection = new NativeConnection { ["contracts"] = "sand,land,asset" };
        var reader = new SandboxNativeContractReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 2, connection);
        Assert.IsFalse(first.IsError, first.Message);
        CollectionAssert.AreEqual(new[] { "asset", "land" }, first.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("sand", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "SandboxContractKey", "land", ["SandboxTokenSymbol", "SandboxContractAddress", "SandboxBlockHash"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var contract = query.Result.Single();
        Assert.AreEqual("land", contract.NativeKey);
        Assert.AreEqual("LAND", contract.Fields["SandboxTokenSymbol"]);
        Assert.AreEqual(SandboxContractQuerySource.ContractAddress("land"), contract.Fields["SandboxContractAddress"]);
        Assert.AreEqual(66, ((string)contract.Fields["SandboxBlockHash"]).Length);
        Assert.IsFalse(contract.Fields.ContainsKey("SandboxTokenName"));

        var changed = new NativeConnection(connection) { ["contracts"] = "land" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

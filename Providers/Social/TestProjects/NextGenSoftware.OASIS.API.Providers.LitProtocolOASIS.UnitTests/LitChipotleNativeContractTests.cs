using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.LitProtocolOASIS.UnitTests;

[TestClass]
public sealed class LitChipotleNativeContractTests
{
    [TestMethod]
    public async Task ImportsReviewedBaseDeploymentsAndProjectsContractRoles()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "litchipotle-public-accounts:0x2105";
        const string registry = "0x3f91deaf16ff7c823ee65081d6bafa1ceea05ffc";
        const string gateway = "0xa2d54cd1d1df1735718a857ac49caf9ecab0093b";
        const string config = "0xaaaaa9120fe271f653cfdb6bf400db93d2dea7aa";
        var connection = new NativeConnection { ["addresses"] = string.Join(",", config, gateway, registry) };
        var reader = new LitChipotleNativeContractReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 2, connection);
        Assert.IsFalse(first.IsError, first.Message);
        CollectionAssert.AreEqual(new[] { registry, gateway }, first.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(config, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "LitChipotleContractAddress", registry, ["LitChipotleContractRole", "LitChipotleContractAddress", "LitChipotleBlockHash"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var contract = query.Result.Single();
        Assert.AreEqual(registry, contract.NativeKey);
        Assert.AreEqual("release registry", contract.Fields["LitChipotleContractRole"]);
        Assert.AreEqual(registry, contract.Fields["LitChipotleContractAddress"]);
        Assert.AreEqual(66, ((string)contract.Fields["LitChipotleBlockHash"]).Length);
        Assert.IsFalse(contract.Fields.ContainsKey("LitChipotleImplementationAddress"));

        var changed = new NativeConnection(connection) { ["addresses"] = registry };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

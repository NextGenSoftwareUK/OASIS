using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS.UnitTests;

[TestClass]
public sealed class ZeroDevKernelNativeContractTests
{
    [TestMethod]
    public async Task ImportsLiveKernelDeploymentsAndProjectsFactoryImplementation()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "zerodev-kernel-v3.3/base";
        var connection = new NativeConnection { ["contracts"] = "meta-factory,kernel,factory" };
        var reader = new ZeroDevKernelNativeContractReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 2, connection);
        Assert.IsFalse(first.IsError, first.Message);
        CollectionAssert.AreEqual(new[] { "factory", "kernel" }, first.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("meta-factory", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "ZeroDevContractRole", "factory", ["ZeroDevKernelImplementation", "ZeroDevContractAddress", "ZeroDevBlockHash"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var contract = query.Result.Single();
        Assert.AreEqual("factory", contract.NativeKey);
        Assert.AreEqual("0xd6cedde84be40893d153be9d467cd6ad37875b28", contract.Fields["ZeroDevKernelImplementation"]);
        Assert.AreEqual("0x2577507b78c2008ff367261cb6285d44ba5ef2e9", contract.Fields["ZeroDevContractAddress"]);
        Assert.AreEqual(66, ((string)contract.Fields["ZeroDevBlockHash"]).Length);
        Assert.IsFalse(contract.Fields.ContainsKey("ZeroDevCodeSha256"));

        var changed = new NativeConnection(connection) { ["contracts"] = "factory" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PimlicoOASIS.UnitTests;

[TestClass]
public sealed class PimlicoNativeEntryPointTests
{
    [TestMethod]
    public async Task ImportsPublicBundlerMetadataAndProjectsEntryPoints()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "pimlico-entry-points";
        var connection = new NativeConnection { ["chainIds"] = "10,1" };
        var reader = new PimlicoNativeEntryPointReader();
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

        var query = await reader.QueryNativeRecordsAsync(source, "PimlicoChainId", "1", ["PimlicoEntryPoints"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var chain = query.Result.Single();
        Assert.AreEqual("1", chain.NativeKey);
        StringAssert.Contains(((string)chain.Fields["PimlicoEntryPoints"]).ToLowerInvariant(),
            "0x0000000071727de22e5e9d8baf0edac6f37da032");
        Assert.IsFalse(chain.Fields.ContainsKey("PimlicoChainId"));

        var changed = new NativeConnection(connection) { ["chainIds"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PinataOASIS.UnitTests;

[TestClass]
public sealed class PinataNativeBlockImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsCanonicalCidVersionsAndProjectsDigestVerifiedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "pinata-public-ipfs-block";
        const string v0 = "QmeBt6f2Dem8QnZuZ8PDRT1iuWpphmza3gP17en2ZoReYR";
        const string v1 = "bafybeiakyi5qsrfkmawmidrk2dlllh2uas23nepbe5j3qktjgiqvyhcz6a";
        var connection = new NativeConnection { ["cids"] = v1 + "," + v0 };
        var reader = new PinataNativeBlockReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(v0, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(v1, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "PinataCid", v1, ["PinataBlockSha256", "PinataBlockBytes"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual(v1, header.NativeKey);
        Assert.AreEqual("0ac23b0944aa602cc40e2ad0d6b59f5404b5b691e12753b82a6932215c1c59f0", header.Fields["PinataBlockSha256"]);
        Assert.AreEqual(344, header.Fields["PinataBlockBytes"]);
        Assert.IsFalse(header.Fields.ContainsKey("PinataCid"));

        var path = new NativeConnection { ["cids"] = v0 + "/file" };
        Assert.IsTrue((await reader.ListNativeDataSourcesAsync(path)).IsError);

        var changed = new NativeConnection(connection) { ["cids"] = v0 };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

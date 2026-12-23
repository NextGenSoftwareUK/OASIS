using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.MidenOASIS.UnitTests;

[TestClass]
public sealed class MidenNativeHeaderImportTests
{
    [TestMethod]
    public async Task ImportsExactMidenHeadersAndProjectsGenesisCommitment()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "miden-testnet-headers";
        var connection = new NativeConnection { ["heights"] = "2,1" };
        var reader = new MidenNativeBlockHeaderReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("2", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "MidenBlockHeight", "1", ["MidenPreviousCommitment", "MidenTimestampUnix"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual("1", header.NativeKey);
        Assert.AreEqual("280189b64c3a22c9d8e6e6c2cd567f58c528fee3b73724a6d855066642d7e567", header.Fields["MidenPreviousCommitment"]);
        Assert.IsTrue((long)header.Fields["MidenTimestampUnix"] > 0);
        Assert.IsFalse(header.Fields.ContainsKey("MidenBlockHeight"));

        var changed = new NativeConnection(connection) { ["heights"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

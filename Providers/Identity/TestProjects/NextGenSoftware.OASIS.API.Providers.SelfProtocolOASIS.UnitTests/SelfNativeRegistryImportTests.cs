using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SelfProtocolOASIS.UnitTests;

[TestClass]
public sealed class SelfNativeRegistryImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsReviewedCeloRegistryRootsAndProjectsPinnedBlockIdentity()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "self-protocol/celo/registry-root/" + SelfProtocolRegistryQuerySource.BlockHash;
        var connection = new NativeConnection { ["attestationIds"] = "4,3,1" };
        var reader = new SelfNativeRegistryReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("1", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(next.IsError, next.Message);
        CollectionAssert.AreEqual(new[] { "3", "4" },
            next.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "SelfProtocolAttestationId", "1", ["SelfProtocolBlockHash", "SelfProtocolRootHex"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual("1", header.NativeKey);
        Assert.AreEqual(SelfProtocolRegistryQuerySource.BlockHash, header.Fields["SelfProtocolBlockHash"]);
        Assert.AreEqual("0x24686f0c78b401c14d09c14900883019fb308cedd9647c4c54490e29c1246b34", header.Fields["SelfProtocolRootHex"]);
        Assert.IsFalse(header.Fields.ContainsKey("SelfProtocolAttestationId"));

        var changed = new NativeConnection(connection) { ["attestationIds"] = "1" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS.UnitTests;

[TestClass]
public sealed class ENSOffchainNativeNameTests
{
    // Reads public ENS names over the live network; excluded from offline runs by TestCategory!=LiveNetwork.
    [TestMethod]
    [TestCategory("LiveNetwork")]
    public async Task ImportsExactProfilesAndProjectsENSIdentityFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "ens-public-names";
        var connection = new NativeConnection { ["names"] = "vitalik.eth,nick.eth" };
        var reader = new ENSOffchainNativeNameReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("nick.eth", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("vitalik.eth", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "name", "vitalik.eth", ["address", "platform"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var profile = query.Result.Single();
        Assert.AreEqual("vitalik.eth", profile.NativeKey);
        Assert.AreEqual("0xd8da6bf26964af9d7eed9e03e53415d37aa96045", profile.Fields["address"]);
        Assert.AreEqual("ens", profile.Fields["platform"]);
        Assert.IsFalse(profile.Fields.ContainsKey("displayName"));

        var changed = new NativeConnection(connection) { ["names"] = "vitalik.eth" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

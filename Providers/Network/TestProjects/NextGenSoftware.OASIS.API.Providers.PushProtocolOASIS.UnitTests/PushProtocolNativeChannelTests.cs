using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PushProtocolOASIS.UnitTests;

[TestClass]
public sealed class PushProtocolNativeChannelTests
{
    [TestMethod]
    public async Task ImportsExactPublicChannelsAndProjectsVerifiedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string firstAddress = "0x90a48d5cf7343b08da12e067680b4c6dbfe551be";
        const string secondAddress = "0xb88460bb2696cab9d66013a05dff29a28330689d";
        const string source = "push-protocol-public-channel/eip155:1";
        var connection = new NativeConnection { ["channelAddresses"] = secondAddress + "," + firstAddress };
        var reader = new PushProtocolNativeChannelReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstAddress, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondAddress, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "PushChannelAddress", secondAddress,
            ["name", "PushChannelVerification"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondAddress, row.NativeKey);
        Assert.AreEqual("Push Protocol", row.Fields["name"]);
        Assert.AreEqual(1, row.Fields["PushChannelVerification"]);
        Assert.IsFalse(row.Fields.ContainsKey("PushChannelChainId"));

        var changed = new NativeConnection(connection) { ["channelAddresses"] = secondAddress };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

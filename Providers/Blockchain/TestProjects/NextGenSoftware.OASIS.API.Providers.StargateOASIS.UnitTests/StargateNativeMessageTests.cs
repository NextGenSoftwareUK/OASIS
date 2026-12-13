using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS;

namespace NextGenSoftware.OASIS.API.Providers.StargateOASIS.UnitTests;

[TestClass]
public sealed class StargateNativeMessageTests
{
    [TestMethod]
    public async Task ImportsExactTokenMessagingReceiptsAndProjectsReceiver()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "stargate-scan-messages";
        const string firstGuid = "0xc231e7d624c94b17121bb4a5763f36cfdc4ebf3ab050d3826f79c0f5f28b358d";
        const string secondGuid = "0xc982ea658259d976eaac00cb2b359d0c53b45774643124ba1223e065836c9590";
        var connection = new NativeConnection { ["messageGuids"] = secondGuid + "," + firstGuid };
        var reader = new LayerZeroNativeMessageReader(ProviderType.StargateOASIS);
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstGuid, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(secondGuid, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "StargateMessageId", firstGuid, ["receiver", "destinationEndpointId", "delivered"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var header = query.Result.Single();
        Assert.AreEqual(firstGuid, header.NativeKey);
        Assert.AreEqual("0x6d6620efa72948c5f68a3c8646d58c00d3f4a980", ((string)header.Fields["receiver"]).ToLowerInvariant());
        Assert.AreEqual(30101L, header.Fields["destinationEndpointId"]);
        Assert.AreEqual(true, header.Fields["delivered"]);
        Assert.IsFalse(header.Fields.ContainsKey("messageJson"));

        var outOfScope = new NativeConnection { ["messageGuids"] = "0x5374b34ff3c61c44177fb941bf7c9e43a1026d077cee5b95b7837365935ecb67" };
        var refused = await reader.ReadNativeRecordsAsync(source, null, 1, outOfScope);
        Assert.IsTrue(refused.IsError);
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", refused.ErrorCode);

        var changed = new NativeConnection(connection) { ["messageGuids"] = firstGuid };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}

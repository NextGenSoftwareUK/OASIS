using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.HyperlaneOASIS;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CrossChain.ProtocolTests.IntegrationTests;

[TestClass]
public class HyperlaneNativeMessageTests
{
    // LiveNetwork: reads the real public API and is only run on GitHub Actions (GITHUB_ACTIONS=true).
    [TestMethod, TestCategory("LiveNetwork")]
    public async Task ImportsExactHyperlaneMessagesAndProjectsDeliveryFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "messages";
        const string firstId = "0xdff587a97d41422b464e2a323e183d95e77e24ac6e46557dcfb8737b0d538f1d";
        const string secondId = "0xecb4e7196f68ffcdb3fa9b12cc2d5781677a5943a7189bfdc222f296284c6c0f";
        var connection = new NativeConnection
        {
            ["messageIds"] = secondId + "," + firstId
        };
        var reader = new HyperlaneNativeMessageReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(secondId, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "messageId", secondId,
            ["originDomainId", "destinationDomainId", "delivered", "destinationTransaction", "deliveredAtUnixSeconds"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(42161L, row.Fields["originDomainId"]);
        Assert.AreEqual(8453L, row.Fields["destinationDomainId"]);
        Assert.AreEqual(true, row.Fields["delivered"]);
        Assert.AreEqual("0x630baa56b782e39c837cef6d845bae68e6c8509830390c14f7d99b48a221426d", row.Fields["destinationTransaction"]);
        Assert.AreEqual(1758327401L, row.Fields["deliveredAtUnixSeconds"]);
        Assert.IsFalse(row.Fields.ContainsKey("messageJson"));

        var otherSelection = new NativeConnection(connection) { ["messageIds"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}

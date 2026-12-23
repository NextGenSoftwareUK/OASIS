using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.SynapseOASIS;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CrossChain.ProtocolTests.IntegrationTests;

[TestClass]
public class SynapseNativeRfqTests
{
    // LiveNetwork: reads the real public API and is only run on GitHub Actions (GITHUB_ACTIONS=true).
    [TestMethod, TestCategory("LiveNetwork")]
    public async Task ImportsExactSynapseRfqTransactionsAndProjectsTypedAmounts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "rfq-transactions";
        const string firstId = "0x03f210c1ca20f922b87e395880ea5af94e84278f4892273643afdf0644491b1d";
        const string secondId = "0x27a82e125fe92741873d9157309939e815072e087c9d7b04227d031120c7ef62";
        var connection = new NativeConnection
        {
            ["transactionIds"] = secondId + "," + firstId
        };
        var reader = new SynapseNativeRfqReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "transactionId", secondId,
            ["originChainId", "destinationChainId", "originAmount", "destinationAmount", "originTimestampUnixSeconds"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(1L, row.Fields["originChainId"]);
        Assert.AreEqual(8453L, row.Fields["destinationChainId"]);
        Assert.AreEqual("0.00015", row.Fields["originAmount"]);
        Assert.AreEqual("0.00013553659312125", row.Fields["destinationAmount"]);
        Assert.AreEqual(1756796423L, row.Fields["originTimestampUnixSeconds"]);
        Assert.IsFalse(row.Fields.ContainsKey("transactionJson"));

        var otherSelection = new NativeConnection(connection) { ["transactionIds"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}

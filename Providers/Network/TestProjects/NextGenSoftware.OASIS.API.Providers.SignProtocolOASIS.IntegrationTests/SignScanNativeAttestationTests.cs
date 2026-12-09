using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS.IntegrationTests;

[TestClass]
public class SignScanNativeAttestationTests
{
    [TestMethod]
    public async Task ImportsExactSignScanAttestationsAndProjectsTypedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "onchain-attestations";
        const string firstId = "onchain_evm_10_0x327a3";
        const string secondId = "onchain_evm_10_0x327a4";
        var connection = new NativeConnection
        {
            ["attestationIds"] = secondId + "," + firstId
        };
        var reader = new SignScanNativeAttestationReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "attestTimestampUnixMilliseconds", 1796454095000L,
            ["chainId", "schemaId", "validUntilUnixSeconds", "transactionHash"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(10L, row.Fields["chainId"]);
        Assert.AreEqual("onchain_evm_10_0x1", row.Fields["schemaId"]);
        Assert.AreEqual(1825877080L, row.Fields["validUntilUnixSeconds"]);
        Assert.AreEqual("0x39a7da4592e04f044af5c2e8cb1cfe75f01bed6d258a447450ad3e36af959200", row.Fields["transactionHash"]);
        Assert.IsFalse(row.Fields.ContainsKey("attestationJson"));

        var otherSelection = new NativeConnection(connection) { ["attestationIds"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}

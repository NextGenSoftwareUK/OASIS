using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.EASOASIS.IntegrationTests;

[TestClass]
public class EasNativeAttestationTests
{
    [TestMethod]
    public async Task ImportsEthereumAttestationsAndProjectsTypedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "attestations";
        const string firstId = "0x2e16187d005d69c97acc8d3df80f4a1283b7d4b9c8f63527d0b4a5715ab68ae2";
        const string secondId = "0xc22ce5f00528b36af5cccd5b127eef1f1453a343bc4d54a51149963a2076c4f9";
        var connection = new NativeConnection
        {
            ["attestationUids"] = secondId + "," + firstId
        };
        var reader = new EasNativeAttestationReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "attestationUid", secondId,
            ["schemaUid", "recipient", "timeUnixSeconds", "expirationUnixSeconds", "transactionHash"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual("0x690321cff187dd1a500afc761b4a1af7364d593bfe99b31fdd38bd4ab10d2b5a", row.Fields["schemaUid"]);
        Assert.AreEqual("0x0000000000000000000000000000000000000000", row.Fields["recipient"]);
        Assert.AreEqual(1795199927L, row.Fields["timeUnixSeconds"]);
        Assert.AreEqual(0L, row.Fields["expirationUnixSeconds"]);
        Assert.AreEqual("0xb73f25cb1ec9ba4ff03c5c528de52102ba2c63588e45019ae33245ef3c47f582", row.Fields["transactionHash"]);
        Assert.IsFalse(row.Fields.ContainsKey("revocationUnixSeconds"));

        var otherSelection = new NativeConnection(connection) { ["attestationUids"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
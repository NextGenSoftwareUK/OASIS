using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.IntegrationTests;

[TestClass]
public class AntelopeNativeBlockTests
{
    [DataTestMethod]
    [DataRow("EOSIOOASIS", "https://eos.api.eosnation.io/",
        "1fd8d21b02c94323dd24f30e10adbc47ebafce1013d5cd5deca7bc92a408545a", "1fd8d21cbc9895f784f57aba238358753e6ccf65b800dabbf1f15e0a77c4fba2", 534303260L, "eoswuhan42bp", 2L)]
    [DataRow("TelosOASIS", "https://telos.greymass.com/",
        "1df94ed06cb76ec2194c1b641e85b7bd55c756f4a05f8749188e233bbeb06484", "1df94ed1d569bfdb557cfd88488a602d768f7293c4279cb1d1fb0a5d59bb57ee", 502877905L, "teloscentral", 2L)]
    public async Task ImportsExactIrreversibleBlocksAndProjectsReceipts(
        string provider, string endpoint, string firstId, string secondId, long height, string producer, long count)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "irreversible-blocks";
        var connection = new NativeConnection
        {
            ["endpoint"] = endpoint, ["blockIds"] = secondId + "," + firstId
        };
        var type = Enum.Parse<ProviderType>(provider);
        var reader = new AntelopeNativeBlockReader(type);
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "height", height,
            ["producer", "transactionCount", "executedTransactionCount"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(producer, row.Fields["producer"]);
        Assert.AreEqual(count, row.Fields["transactionCount"]);
        Assert.IsInstanceOfType(row.Fields["executedTransactionCount"], typeof(long));
        Assert.IsFalse(row.Fields.ContainsKey("blockJson"));
        var other = new AntelopeNativeBlockReader(type == ProviderType.EOSIOOASIS ? ProviderType.TelosOASIS : ProviderType.EOSIOOASIS);
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await other.ListNativeDataSourcesAsync(connection)).ErrorCode);

        var otherSelection = new NativeConnection(connection) { ["blockIds"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.MoralisOASIS.UnitTests;

[TestClass]
public sealed class MoralisNativeTransactionImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ReadsExactEthereumTransactionsAndProjectsTypedFields()
    {
        const string first = "0x01174cae716fdfa2a255dbb11902c9a1655e9555f97c7bf45332c07764035f1e";
        const string second = "0x742b63cbe0d00b8ae8b34afe0668e0f934aa4470233408c7b1fd7aa9046c28ff";
        var apiKey = Environment.GetEnvironmentVariable("MORALIS_API_KEY");
        Assert.IsFalse(string.IsNullOrWhiteSpace(apiKey), "Provision the protected MORALIS_API_KEY fixture.");
        var connection = new NativeConnection { ["apiKey"] = apiKey, ["transactionHashes"] = $"{second},{first}" };
        var reader = new MoralisNativeTransactionReader();
        const string source = "moralis-ethereum-transactions";
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var page = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual(first, page.Result.Records.Single().NativeKey);
        Assert.AreEqual("0", page.Result.Records.Single().Fields["MoralisValueWei"]);
        Assert.IsNotNull(page.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, page.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(second, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "MoralisBlockHeight", 19694600L,
            ["MoralisBlockHash", "MoralisValueWei", "MoralisSuccessful", "MoralisBlockTimestampUtc"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var row = projected.Result.Single();
        Assert.AreEqual(second, row.NativeKey);
        Assert.AreEqual("0x0e42ed6929ae5178e03ad73fec225dd0dceace864efda637a64b7d6074ab04bc", row.Fields["MoralisBlockHash"]);
        Assert.AreEqual("19777831881684279", row.Fields["MoralisValueWei"]);
        Assert.AreEqual(true, row.Fields["MoralisSuccessful"]);
        Assert.AreEqual(DateTimeKind.Utc, ((DateTime)row.Fields["MoralisBlockTimestampUtc"]).Kind);
        Assert.IsFalse(row.Fields.ContainsKey("MoralisBlockHeight"));

        connection["transactionHashes"] = second;
        var changed = await reader.ReadNativeRecordsAsync(source, page.Result.ContinuationToken, 1, connection);
        Assert.IsTrue(changed.IsError, "The continuation token must remain bound to the original selection.");
    }
}

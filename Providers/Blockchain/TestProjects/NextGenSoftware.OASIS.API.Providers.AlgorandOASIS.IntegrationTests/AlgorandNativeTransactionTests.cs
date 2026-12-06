using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.AlgorandOASIS.IntegrationTests;

[TestClass]
public class AlgorandNativeTransactionTests
{
    [TestMethod]
    public async Task ImportsConfirmedAlgorandRoundsUsingNativeTokensAndProjectsPaymentFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "confirmed-transactions";
        const string firstId = "HIVFZDUCIWMMFYTWOELJQ7QOO4NSJXFLNI6YS6LJVAR3DAEKV6EQ";
        const string secondId = "4MQE47MV2BSUZWVLZI4DYQOEHFLESAWAKEDLR2ELVDBTUWEXB7TA";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://mainnet-idx.algonode.cloud/", ["genesisId"] = "mainnet-v1.0",
            ["genesisHash"] = "wGHE2Pwdvd7S12BL5FaOP20EGYesN73ktiC1qzkkit8=",
            ["fromRound"] = "67593025", ["toRound"] = "67593025"
        };
        var reader = new AlgorandNativeTransactionReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondId, second.Result.Records.Single().NativeKey);
        Assert.AreEqual(3800086994m, second.Result.Records.Single().Fields["assetId"]);
        Assert.AreEqual(1m, second.Result.Records.Single().Fields["assetAmount"]);

        var projection = await reader.QueryNativeRecordsAsync(source, "transactionId", firstId,
            ["confirmedRound", "paymentMicroAlgos", "feeMicroAlgos", "transactionType"], 1, connection);
        Assert.IsFalse(projection.IsError, projection.Message);
        var record = projection.Result.Single();
        Assert.AreEqual(firstId, record.NativeKey);
        Assert.AreEqual(67593025L, record.Fields["confirmedRound"]);
        Assert.AreEqual(210000m, record.Fields["paymentMicroAlgos"]);
        Assert.AreEqual(1000m, record.Fields["feeMicroAlgos"]);
        Assert.AreEqual("pay", record.Fields["transactionType"]);

        var wrongRange = new NativeConnection(connection) { ["fromRound"] = "67593024" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, wrongRange)).IsError);
        var wrongNetwork = new NativeConnection(connection) { ["genesisId"] = "wrong-network" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongNetwork)).ErrorCode);
    }
}

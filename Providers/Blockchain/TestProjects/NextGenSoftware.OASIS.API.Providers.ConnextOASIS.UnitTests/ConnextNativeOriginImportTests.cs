using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ConnextOASIS.UnitTests;

[TestClass]
public sealed class ConnextNativeOriginImportTests
{
    private static string Key()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_BLOCKSCOUT_API_KEY");
        Assert.IsFalse(string.IsNullOrWhiteSpace(key), "NOT RUN: set OASIS_BLOCKSCOUT_API_KEY.");
        return key;
    }

    [TestMethod]
    public async Task RefusesToReadWithoutTheCallersBlockscoutKeyAndSaysHowToSupplyIt()
    {
        var connection = new NativeConnection
        {
            ["events"] = JsonSerializer.Serialize(new[] { new { transferId = "0x" + new string('1', 64),
                transactionHash = "0x" + new string('2', 64), blockHash = "0x" + new string('3', 64), blockNumber = 1L, logIndex = 0 } })
        };
        var result = await new ConnextNativeOriginEventReader().ListNativeDataSourcesAsync(connection);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", result.ErrorCode);
        StringAssert.Contains(result.Message, "Supply apiKey");
        Assert.IsFalse(result.Message.Contains("://api.", StringComparison.Ordinal), result.Message);
    }

    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsExactEthereumOriginEventsAndProjectsTheirIndexedIdentity()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "connext-ethereum-origin";
        var firstEvent = new Origin("0x1b22bd0c1c12485069ce19c7bc3f6298e86aeb6460006e3e38887783bf267f66",
            "0x271782eebbb0ad943a6af3431011268498a647acdb5c481c7abe19ddefb9f501",
            "0x2e2d08d26f630009df53f0ad0d9db500b9256a799065b9df058f654c97bf8c2b", 23274467, 558);
        var secondEvent = new Origin("0x7c0c4ca4f09d21feac9ab324a5bb35ffb6f23723319568a109e1073cadee42ce",
            "0xa752ce7e2af748be17a6f69230a920f043d0d1e91b7af0b4d6a2c6940127fcbb",
            "0x0f8957904d6f8b4e9a7b73322c2052fd21bc3cc29ee980b9067c86f321cb58ca", 23276094, 106);
        var connection = For(secondEvent, firstEvent);
        var reader = new ConnextNativeOriginEventReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstEvent.TransferId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondEvent.TransferId, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "ConnextTransferId", firstEvent.TransferId,
            ["ConnextOriginBlockHash", "ConnextOriginLogIndex"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(firstEvent.TransferId, row.NativeKey);
        Assert.AreEqual(firstEvent.BlockHash, row.Fields["ConnextOriginBlockHash"]);
        Assert.AreEqual((long)firstEvent.LogIndex, row.Fields["ConnextOriginLogIndex"]);
        Assert.IsFalse(row.Fields.ContainsKey("ConnextTransferId"));

        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1,
            For(firstEvent with { LogIndex = firstEvent.LogIndex + 1 }))).IsError);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1,
            For(firstEvent))).IsError);
    }

    private static NativeConnection For(params Origin[] events) => new()
    {
        ["apiKey"] = Key(),
        ["events"] = JsonSerializer.Serialize(events, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
    };

    private sealed record Origin(string TransferId, string TransactionHash, string BlockHash, long BlockNumber, int LogIndex);
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.TONOASIS.IntegrationTests;

[TestClass]
public class TonNativeTransactionTests
{
    [TestMethod]
    public async Task ImportsFinalizedTonAccountPagesAndProjectsTypedMainnetTransactions()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string account = "-1:3333333333333333333333333333333333333333333333333333333333333333";
        const string firstHash = "a585625c93cd68c8d6c5ee845f9fc36f48ee28561aaa062582eb5d91175a2ecc";
        const string secondHash = "21723079488166b5596ec7afc958f427e7797ce28e3ac21acff28135d85f8a82";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://toncenter.com/api/v3/", ["account"] = account,
            ["fromLt"] = "121107225000001", ["toLt"] = "121107225000002"
        };
        var reader = new TonNativeTransactionReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(account, sources.Result.Single().Name);
        await PacePublicRequestAsync();

        var first = await reader.ReadNativeRecordsAsync(account, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstHash, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        await PacePublicRequestAsync();
        var second = await reader.ReadNativeRecordsAsync(account, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondHash, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        await PacePublicRequestAsync();
        var query = await reader.QueryNativeRecordsAsync(account, "logicalTime", 121107225000002L,
            ["masterchainSequence", "totalFeesNanoTon", "finalStatus"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var record = query.Result.Single();
        Assert.AreEqual(secondHash, record.NativeKey);
        Assert.AreEqual(109804465L, record.Fields["masterchainSequence"]);
        Assert.AreEqual(0L, record.Fields["totalFeesNanoTon"]);
        Assert.AreEqual("active", record.Fields["finalStatus"]);

        var changed = new NativeConnection(connection) { ["fromLt"] = "121107225000002" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(account, first.Result.ContinuationToken, 1, changed)).IsError);
    }

    private static Task PacePublicRequestAsync() => Task.Delay(TimeSpan.FromMilliseconds(1200));
}

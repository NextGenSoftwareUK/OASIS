using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.EclipseOASIS.IntegrationTests;

[TestClass]
public class EclipseNativeTransactionTests
{
    [TestMethod]
    public async Task ImportsFinalizedEclipseTransactionsAndProjectsNativeFeesAndSlots()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "finalized-transactions";
        const string firstHash = "2z6jHietv322pb1Jiji1TaGCdJBDweDJdHzeSsgMUdPE6eqHppFDGysHQuLtpppXvwaM198yLUVaWmNKXEJUPE1n";
        const string secondHash = "49nsej7y7EdsEzJPDWoP8NmS8vYV1UfXNARJRYsTBSDanFzLnouw13ShQXPB3spTba2J6DnrXCRdgMA7wTygVkja";
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "https://mainnetbeta-rpc.eclipse.xyz/", ["genesisHash"] = "EAQLJCV2mh23BsK2P9oYpV5CHVLDNHTxYss3URrNmg3s",
            ["signatures"] = secondHash + "," + firstHash
        };
        var reader = new EclipseNativeTransactionReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstHash, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondHash, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "slot", 207470001L,
            ["feeAtomic", "slot", "instructionCount", "succeeded"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var tx = mapped.Result.Single();
        Assert.AreEqual(secondHash, tx.NativeKey);
        Assert.AreEqual(50L, tx.Fields["feeAtomic"]);
        Assert.AreEqual(207470001L, tx.Fields["slot"]);
        Assert.AreEqual(1L, tx.Fields["instructionCount"]);
        Assert.AreEqual(true, tx.Fields["succeeded"]);

        var changed = new NativeConnection(connection) { ["signatures"] = firstHash };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        var wrongNetwork = new NativeConnection(connection) { ["genesisHash"] = new string('1', 32) };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongNetwork)).ErrorCode);
    }
}

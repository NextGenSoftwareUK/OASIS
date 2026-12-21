using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SuiOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class SuiNativeDataTests
{
    [TestMethod]
    public async Task ImportsCheckpointedSuiTransactionsAndVirtuallyProjectsTheirStatus()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_SUI");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var graphql)
            && graphql.IsLoopback, "An isolated Sui GraphQL local network is required.");
        var genesis = Environment.GetEnvironmentVariable("OASIS_TRACK4_SUI_GENESIS");
        var firstTransfer = Environment.GetEnvironmentVariable("OASIS_TRACK4_SUI_FUND_FIRST");
        var secondTransfer = Environment.GetEnvironmentVariable("OASIS_TRACK4_SUI_FUND_SECOND");
        Assert.IsFalse(string.IsNullOrEmpty(genesis) || string.IsNullOrEmpty(firstTransfer) ||
            string.IsNullOrEmpty(secondTransfer) || firstTransfer == secondTransfer,
            "Two real local faucet payments and the network genesis checkpoint are required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var digests = new[] { firstTransfer!, secondTransfer! }.Order(StringComparer.Ordinal).ToArray();
        var prior = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            const string source = "checkpointed-transactions";
            var reader = new SuiNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = endpoint!,
                ["genesisDigest"] = genesis!,
                ["transactionDigests"] = firstTransfer + "," + secondTransfer
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(source, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(digests[0], first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual(digests[1], second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var selected = await reader.QueryNativeRecordsAsync(source, "transactionDigest", secondTransfer!,
                ["checkpoint", "status", "sender"], 1, connection, deadline.Token);
            Assert.IsFalse(selected.IsError, selected.Message);
            Assert.AreEqual(secondTransfer!, selected.Result.Single().NativeKey);
            Assert.IsTrue((long)selected.Result.Single().Fields["checkpoint"] > 0);
            Assert.AreEqual("SUCCESS", selected.Result.Single().Fields["status"]);
            var wrong = new NativeConnection(connection) { ["genesisDigest"] = new string(genesis![0] == '2' ? '3' : '2', 43) };
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED",
                (await reader.ListNativeDataSourcesAsync(wrong, deadline.Token)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = prior;
        }
    }
}

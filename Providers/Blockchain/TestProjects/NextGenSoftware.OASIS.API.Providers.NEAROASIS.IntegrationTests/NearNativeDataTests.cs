using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.NEAROASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class NearNativeDataTests
{
    [TestMethod]
    public async Task ImportsFinalizedSandboxTransactionsAndVirtuallyProjectsOriginalReceiver()
    {
        string Require(string variable) => Environment.GetEnvironmentVariable(variable)
            ?? throw new InvalidOperationException("Missing NEAR sandbox setting " + variable);
        var endpoint = Require("OASIS_TRACK4_NEAR_RPC");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var sandbox) && sandbox.IsLoopback,
            "An isolated NEAR sandbox is required.");
        var chain = Require("OASIS_TRACK4_NEAR_CHAIN");
        var signer = Require("OASIS_TRACK4_NEAR_SIGNER");
        var receiver = Require("OASIS_TRACK4_NEAR_RECEIVER");
        var ids = Require("OASIS_TRACK4_NEAR_TXIDS").Split(',').Order(StringComparer.Ordinal).ToArray();
        Assert.AreEqual(2, ids.Length);

        var prior = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        try
        {
            const string source = "finalized-transactions";
            var reader = new NearNativeDataReader();
            var connection = new NativeConnection
            {
                ["rpcUrl"] = endpoint, ["chainId"] = chain, ["signerId"] = signer,
                ["transactionHashes"] = string.Join(',', ids.Reverse())
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(source, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(ids[0], first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual(ids[1], second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var query = await reader.QueryNativeRecordsAsync(source, "transactionHash", ids[1],
                ["receiverId", "signerId"], 1, connection, deadline.Token);
            Assert.IsFalse(query.IsError, query.Message);
            Assert.AreEqual(ids[1], query.Result.Single().NativeKey);
            Assert.AreEqual(receiver, query.Result.Single().Fields["receiverId"]);
            Assert.AreEqual(signer, query.Result.Single().Fields["signerId"]);
            var wrong = new NativeConnection(connection) { ["chainId"] = "wrong" };
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED",
                (await reader.ListNativeDataSourcesAsync(wrong, deadline.Token)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = prior;
        }
    }
}

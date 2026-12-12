using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.TRONOASIS.IntegrationTests;

[Collection("TRON native fixture")]
public class TronNativeDataTests
{
    [Fact]
    public async Task ImportsSolidifiedTransactionsAndVirtuallyProjectsBlockNumber()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_TRON");
        Assert.True(Uri.TryCreate(endpoint, UriKind.Absolute, out var node) && node.IsLoopback,
            "A disposable private Java-Tron node is required.");
        const string genesis = "0000000000000000c93baa76a4a508f798a96f59156d9eb17ecede8ec845df2f";
        var txOne = Environment.GetEnvironmentVariable("OASIS_TRACK4_TRON_TX_ONE");
        var txTwo = Environment.GetEnvironmentVariable("OASIS_TRACK4_TRON_TX_TWO");
        Assert.True(txOne?.Length == 64 && txTwo?.Length == 64 && txOne != txTwo,
            "Two exact solidified fixture transactions are required.");
        var hashes = new[] { txOne, txTwo }.Order(StringComparer.Ordinal).ToArray();
        var reader = new TronNativeDataReader();
        var connection = new NativeConnection
        {
            ["endpoint"] = endpoint,
            ["genesisBlockId"] = genesis,
            ["transactionHashes"] = txOne + "," + txTwo
        };
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        try
        {
            const string source = "solidified-transactions";
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.False(sources.IsError, sources.Message);
            Assert.Equal(source, Assert.Single(sources.Result).Name);

            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
            Assert.False(first.IsError, first.Message);
            Assert.Equal(hashes[0], Assert.Single(first.Result.Records).NativeKey);
            var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.False(second.IsError, second.Message);
            Assert.Equal(hashes[1], Assert.Single(second.Result.Records).NativeKey);
            Assert.Null(second.Result.ContinuationToken);

            var projection = await reader.QueryNativeRecordsAsync(source, "transactionHash", txTwo,
                ["blockNumber", "transactionInfo"], 1, connection, deadline.Token);
            Assert.False(projection.IsError, projection.Message);
            var record = Assert.Single(projection.Result);
            Assert.Equal(txTwo, record.NativeKey);
            Assert.True((long)record.Fields["blockNumber"] > 0);
            var wrongChain = new NativeConnection(connection) { ["genesisBlockId"] = new string('f', 64) };
            var refused = await reader.ListNativeDataSourcesAsync(wrongChain, deadline.Token);
            Assert.Equal("NATIVE_IMPORT_CONNECTION_REFUSED", refused.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}

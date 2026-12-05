using Xunit;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ElrondOASIS.IntegrationTests;

public class MultiversXNativeTransactionTests
{
    [Fact]
    public async Task ImportsNotarizedMultiversXTransactionsAndProjectsGasAndShardIdentity()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "notarized-transactions";
        const string firstHash = "3e4c1648b5cb8f3b9f4709c2ed6d2496efaebddbca1a76926114095e3afd4a92";
        const string secondHash = "d33cfc514b5818e80925d0f3d6cb2cb7b03c89e4ea6a9a7655c92a57d0421487";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://gateway.multiversx.com/", ["chainId"] = "1",
            ["transactionHashes"] = secondHash + "," + firstHash
        };
        var reader = new MultiversXNativeTransactionReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.False(sources.IsError, sources.Message);
        Assert.Equal(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.False(first.IsError, first.Message);
        Assert.Equal(firstHash, first.Result.Records.Single().NativeKey);
        Assert.NotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.False(second.IsError, second.Message);
        Assert.Equal(secondHash, second.Result.Records.Single().NativeKey);
        Assert.Null(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "gasUsed", 6075500L,
            ["valueAtomic", "destinationShard", "destinationMetachainNonce", "status"], 1, connection);
        Assert.False(mapped.IsError, mapped.Message);
        var tx = mapped.Result.Single();
        Assert.Equal(secondHash, tx.NativeKey);
        Assert.Equal("0", tx.Fields["valueAtomic"]);
        Assert.Equal(4294967295L, tx.Fields["destinationShard"]);
        Assert.Equal(43567870L, tx.Fields["destinationMetachainNonce"]);
        Assert.Equal("success", tx.Fields["status"]);

        var changed = new NativeConnection(connection) { ["transactionHashes"] = firstHash };
        Assert.True((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        var wrongNetwork = new NativeConnection(connection) { ["chainId"] = "T" };
        Assert.Equal("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongNetwork)).ErrorCode);
    }
}

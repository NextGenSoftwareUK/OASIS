using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class EthereumNativeLogTests
{
    [TestMethod]
    public async Task PagesAndVirtuallyMapsFinalizedLogsFromAnApplicationContract()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        static string Fixture(string setting) => Environment.GetEnvironmentVariable(setting)
            ?? throw new InvalidOperationException("The disposable Ethereum fixture requires " + setting);

        var endpoint = new Uri(Fixture("OASIS_TRACK4_EVM_URL"));
        Assert.IsTrue(endpoint.IsLoopback);
        var contract = Fixture("OASIS_TRACK4_EVM_CONTRACT").ToLowerInvariant();
        var expectedFirst = Fixture("OASIS_TRACK4_EVM_TX_FIRST").ToLowerInvariant();
        var expectedSecond = Fixture("OASIS_TRACK4_EVM_TX_SECOND").ToLowerInvariant();
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var provider = Enum.Parse<ProviderType>(Fixture("OASIS_TRACK4_EVM_PROVIDER"));
            var chain = Fixture("OASIS_TRACK4_EVM_CHAIN");
            var reader = new EvmNativeLogReader(provider);
            Assert.AreEqual(provider, reader.NativeDataProviderType);
            var connection = new NativeConnection
            {
                ["rpcUrl"] = endpoint.AbsoluteUri,
                ["chainId"] = chain,
                ["contract"] = contract,
                ["fromBlock"] = Fixture("OASIS_TRACK4_EVM_FROM"),
                ["toBlock"] = Fixture("OASIS_TRACK4_EVM_TO")
            };

            Assert.AreEqual("eip155:" + chain, reader.DescribeNativeConnection(connection));
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(contract, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(contract, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(expectedFirst, first.Result.Records.Single().Fields["transactionHash"]);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(contract, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            var original = second.Result.Records.Single();
            Assert.AreEqual(expectedSecond, original.Fields["transactionHash"]);
            Assert.IsNull(second.Result.ContinuationToken);

            var query = await reader.QueryNativeRecordsAsync(contract, "transactionHash", expectedSecond,
                new[] { "blockHash", "topicsJson" }, 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var match = query.Result.Single();
            Assert.AreEqual(original.NativeKey, match.NativeKey);
            Assert.AreEqual(original.Fields["blockHash"], match.Fields["blockHash"]);
            Assert.AreEqual(original.Fields["topicsJson"], match.Fields["topicsJson"]);
            var wrongChain = new NativeConnection(connection) { ["chainId"] = "1" };
            var refusal = await reader.ListNativeDataSourcesAsync(wrongChain);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", refusal.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}

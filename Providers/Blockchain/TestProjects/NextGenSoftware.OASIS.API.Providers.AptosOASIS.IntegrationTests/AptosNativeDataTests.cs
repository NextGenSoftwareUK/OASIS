using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.AptosOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class AptosNativeDataTests
{
    [TestMethod]
    public async Task ImportsOriginalAptosTransactionsAndVirtuallyProjectsTheirStatus()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_APTOS");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var fullnode)
            && fullnode.IsLoopback, "An isolated Aptos local testnet is required.");
        Assert.IsTrue(byte.TryParse(Environment.GetEnvironmentVariable("OASIS_TRACK4_APTOS_CHAIN_ID"), out var chainId));
        var chain = chainId.ToString(CultureInfo.InvariantCulture);
        var publish = Environment.GetEnvironmentVariable("OASIS_TRACK4_APTOS_PUBLISH");
        var initialize = Environment.GetEnvironmentVariable("OASIS_TRACK4_APTOS_INITIALIZE");
        Assert.IsFalse(string.IsNullOrEmpty(publish) || string.IsNullOrEmpty(initialize) || publish == initialize,
            "The fixture must commit a package publication and a separate initialization.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var hashes = new[] { publish!, initialize! }.Order(StringComparer.Ordinal).ToArray();
        var prior = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            const string source = "account-transactions";
            var reader = new AptosNativeDataReader();
            var connection = new NativeConnection
            {
                ["rpcUrl"] = endpoint!,
                ["chainId"] = chain,
                ["transactionHashes"] = publish + "," + initialize
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(source, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(hashes[0], first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual(hashes[1], second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var selected = await reader.QueryNativeRecordsAsync(source, "transactionHash", initialize!,
                ["version", "success", "payload"], 1, connection, deadline.Token);
            Assert.IsFalse(selected.IsError, selected.Message);
            Assert.AreEqual(initialize!, selected.Result.Single().NativeKey);
            Assert.IsTrue(ulong.TryParse((string)selected.Result.Single().Fields["version"], out _));
            Assert.AreEqual(true, selected.Result.Single().Fields["success"]);
            var wrong = new NativeConnection(connection) { ["chainId"] = (chainId == 0 ? 1 : 0).ToString(CultureInfo.InvariantCulture) };
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED",
                (await reader.ListNativeDataSourcesAsync(wrong, deadline.Token)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = prior;
        }
    }
}

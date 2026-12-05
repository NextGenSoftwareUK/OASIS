using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.StellarOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class StellarNativeDataTests
{
    [TestMethod]
    public async Task ImportsOriginalHorizonTransactionsAndVirtuallyProjectsTheirLedger()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_STELLAR");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var horizon)
            && horizon.IsLoopback, "An isolated Stellar quickstart network is required.");
        const string passphrase = "Standalone Network ; February 2017";
        using var http = new HttpClient { BaseAddress = horizon };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        async Task<(string Hash, long Ledger)> Fund()
        {
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var account = StellarOASIS.AccountIdForPrivateKey(key);
            using var funded = await http.GetAsync("friendbot?addr=" + Uri.EscapeDataString(account), deadline.Token);
            funded.EnsureSuccessStatusCode();
            for (var attempt = 0; attempt < 12; attempt++)
            {
                using var history = await http.GetAsync("accounts/" + account + "/transactions?limit=1", deadline.Token);
                if (history.StatusCode != System.Net.HttpStatusCode.NotFound)
                {
                    history.EnsureSuccessStatusCode();
                    using var response = JsonDocument.Parse(await history.Content.ReadAsByteArrayAsync(deadline.Token));
                    var entries = response.RootElement.GetProperty("_embedded").GetProperty("records");
                    if (entries.GetArrayLength() == 1)
                    {
                        var transaction = entries[0];
                        return (transaction.GetProperty("hash").GetString()!, transaction.GetProperty("ledger").GetInt64());
                    }
                }
                await Task.Delay(TimeSpan.FromSeconds(1), deadline.Token);
            }
            throw new InvalidOperationException("Horizon did not ingest the fixture account's funding transaction.");
        }

        var firstWritten = await Fund();
        var secondWritten = await Fund();
        var hashes = new[] { firstWritten.Hash, secondWritten.Hash }.Order(StringComparer.Ordinal).ToArray();
        var prior = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            const string source = "ledger-transactions";
            var reader = new StellarNativeDataReader();
            var connection = new NativeConnection
            {
                ["rpcUrl"] = endpoint!,
                ["networkPassphrase"] = passphrase,
                ["transactionHashes"] = firstWritten.Hash + "," + secondWritten.Hash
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

            var selected = await reader.QueryNativeRecordsAsync(source, "transactionHash", secondWritten.Hash,
                ["ledger", "successful"], 1, connection, deadline.Token);
            Assert.IsFalse(selected.IsError, selected.Message);
            Assert.AreEqual(secondWritten.Hash, selected.Result.Single().NativeKey);
            Assert.AreEqual(secondWritten.Ledger, selected.Result.Single().Fields["ledger"]);
            Assert.AreEqual(true, selected.Result.Single().Fields["successful"]);
            var wrong = new NativeConnection(connection) { ["networkPassphrase"] = "wrong" };
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED",
                (await reader.ListNativeDataSourcesAsync(wrong, deadline.Token)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = prior;
        }
    }
}

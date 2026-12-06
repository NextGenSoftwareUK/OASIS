using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.XRPLOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class XrplNativeDataTests
{
    [TestMethod]
    public async Task ImportsValidatedTransactionsAndVirtuallyProjectsNativePaymentFields()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_XRPL");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var rpc) && rpc.IsLoopback,
            "A disposable standalone XRP Ledger is required.");
        using var client = new HttpClient { BaseAddress = rpc };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var destination = XRPLOASIS.AddressForPrivateKey(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        var known = new HashSet<string>(StringComparer.Ordinal);
        async Task<string> Payment(string amount)
        {
            var submitted = await RpcAsync(client, "submit", new
            {
                secret = "snoPBrXtMeMyMHUVTgbuqAfg1SUTb",
                tx_json = new
                {
                    TransactionType = "Payment",
                    Account = "rHb9CJAWyB4rj91VRWn96DkukG4bwdtyTh",
                    Destination = destination,
                    Amount = amount
                }
            }, deadline.Token);
            Assert.AreEqual("tesSUCCESS", submitted.GetProperty("engine_result").GetString());
            await RpcAsync(client, "ledger_accept", new { }, deadline.Token);
            while (true)
            {
                var validated = await RpcAsync(client, "account_tx", new
                {
                    account = destination,
                    ledger_index_min = -1,
                    ledger_index_max = -1,
                    api_version = 2
                }, deadline.Token);
                foreach (var entry in validated.GetProperty("transactions").EnumerateArray())
                {
                    if (entry.GetProperty("validated").ValueKind != JsonValueKind.True)
                        continue;
                    var hash = entry.GetProperty("hash").GetString()!;
                    if (known.Add(hash))
                        return hash;
                }
                await Task.Delay(200, deadline.Token);
            }
        }

        var firstHash = await Payment("1000000000");
        var secondHash = await Payment("100000000");
        var hashes = new[] { firstHash, secondHash }.Order(StringComparer.Ordinal).ToArray();
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            const string source = "validated-transactions";
            var reader = new XrplNativeDataReader();
            var connection = new NativeConnection { ["rpcUrl"] = endpoint!, ["transactionHashes"] = firstHash + "," + secondHash };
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
            var query = await reader.QueryNativeRecordsAsync(source, "transactionHash", secondHash,
                ["Destination", "transactionResult"], 1, connection, deadline.Token);
            Assert.IsFalse(query.IsError, query.Message);
            Assert.AreEqual(secondHash, query.Result.Single().NativeKey);
            Assert.AreEqual(destination, query.Result.Single().Fields["Destination"]);
            Assert.AreEqual("tesSUCCESS", query.Result.Single().Fields["transactionResult"]);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object parameters, CancellationToken token)
    {
        using var answer = await client.PostAsJsonAsync("", new { method, @params = new[] { parameters } },
            new JsonSerializerOptions { PropertyNamingPolicy = null }, token);
        answer.EnsureSuccessStatusCode();
        using var snapshot = JsonDocument.Parse(await answer.Content.ReadAsByteArrayAsync(token));
        var result = snapshot.RootElement.GetProperty("result");
        if (result.TryGetProperty("error", out var error))
            throw new InvalidOperationException(method + " failed on standalone rippled: " + error.GetString());
        return result.Clone();
    }
}

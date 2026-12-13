using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.EclipseOASIS.IntegrationTests;

[TestClass]
public class EclipseNativeTransactionTests
{
    private const string Endpoint = "https://mainnetbeta-rpc.eclipse.xyz/";
    private const string GenesisHash = "EAQLJCV2mh23BsK2P9oYpV5CHVLDNHTxYss3URrNmg3s";
    [TestMethod]
    public async Task ImportsFinalizedEclipseTransactionsAndProjectsNativeFeesAndSlots()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "finalized-transactions";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var oracle = new HttpClient { MaxResponseContentBufferSize = 8 * 1024 * 1024 };
        var fixture = await ReadFinalizedBlocksAsync(oracle, deadline.Token);
        var firstHash = fixture[0].Signature;
        var secondHash = fixture[1].Signature;
        var connection = new NativeConnection
        {
            ["rpcUrl"] = Endpoint, ["genesisHash"] = GenesisHash,
            ["signatures"] = secondHash + "," + firstHash
        };
        var reader = new EclipseNativeTransactionReader();
        await WaitForPublicEndpointAsync(deadline.Token);
        var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        await WaitForPublicEndpointAsync(deadline.Token);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstHash, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        await WaitForPublicEndpointAsync(deadline.Token);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondHash, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        await WaitForPublicEndpointAsync(deadline.Token);
        var mapped = await reader.QueryNativeRecordsAsync(source, "slot", fixture[1].Slot,
            ["feeAtomic", "slot", "instructionCount", "succeeded"], 1, connection, deadline.Token);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var tx = mapped.Result.Single();
        Assert.AreEqual(secondHash, tx.NativeKey);
        Assert.AreEqual(fixture[1].Fee, tx.Fields["feeAtomic"]);
        Assert.AreEqual(fixture[1].Slot, tx.Fields["slot"]);
        Assert.AreEqual(fixture[1].Instructions, tx.Fields["instructionCount"]);
        Assert.AreEqual(true, tx.Fields["succeeded"]);

        await WaitForPublicEndpointAsync(deadline.Token);
        var changed = new NativeConnection(connection) { ["signatures"] = firstHash };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed, deadline.Token)).IsError);
        await WaitForPublicEndpointAsync(deadline.Token);
        var wrongNetwork = new NativeConnection(connection) { ["genesisHash"] = new string('1', 32) };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongNetwork, deadline.Token)).ErrorCode);
    }

    private static async Task<FixtureTransaction[]> ReadFinalizedBlocksAsync(HttpClient oracle, CancellationToken token)
    {
        var tip = (await RpcAsync(oracle, "getSlot", [new { commitment = "finalized" }], token)).GetInt64();
        var slots = await RpcAsync(oracle, "getBlocks", [tip - 90, tip - 30, new { commitment = "finalized" }], token);
        var selected = new List<FixtureTransaction>(2);
        foreach (var slot in slots.EnumerateArray().Reverse().Take(10).Select(value => value.GetInt64()))
        {
            var block = await RpcAsync(oracle, "getBlock", [slot, new
            {
                commitment = "finalized", encoding = "json", maxSupportedTransactionVersion = 0,
                transactionDetails = "full", rewards = false
            }], token);
            foreach (var item in block.GetProperty("transactions").EnumerateArray())
            {
                var transaction = item.GetProperty("transaction");
                var meta = item.GetProperty("meta");
                if (meta.ValueKind != JsonValueKind.Object || meta.GetProperty("err").ValueKind != JsonValueKind.Null)
                    continue;
                var signature = transaction.GetProperty("signatures")[0].GetString()!;
                var instructions = transaction.GetProperty("message").GetProperty("instructions").GetArrayLength();
                selected.Add(new FixtureTransaction(signature, slot, meta.GetProperty("fee").GetInt64(), instructions));
                break;
            }
            if (selected.Count == 2)
            {
                var ordered = selected.OrderBy(value => value.Signature, StringComparer.Ordinal).ToArray();
                Console.WriteLine($"Eclipse finalized fixtures at slots {ordered[0].Slot} and {ordered[1].Slot}");
                return ordered;
            }
        }

        throw new InvalidOperationException("Eclipse did not provide two successful transactions in separate finalized slots.");
    }

    // The public RPC permits three calls per second. Give each reader operation its own interval.
    private static Task WaitForPublicEndpointAsync(CancellationToken token) =>
        Task.Delay(TimeSpan.FromMilliseconds(1100), token);

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] parameters, CancellationToken token)
    {
        await WaitForPublicEndpointAsync(token);
        using var response = await client.PostAsJsonAsync(Endpoint, new { jsonrpc = "2.0", id = 1, method, @params = parameters }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = document.RootElement;
        Assert.IsFalse(root.TryGetProperty("error", out var error), error.ValueKind == JsonValueKind.Undefined ? "" : error.GetRawText());
        var result = root.GetProperty("result");
        Assert.AreNotEqual(JsonValueKind.Null, result.ValueKind, method);
        return result.Clone();
    }

    private sealed record FixtureTransaction(string Signature, long Slot, long Fee, long Instructions);
}

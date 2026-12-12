using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.FilecoinOASIS.IntegrationTests;

[TestClass]
public class LotusNativeMessageTests
{
    private const string Endpoint = "https://api.node.glif.io/rpc/v1";

    [TestMethod]
    public async Task ImportsExactMainnetMessagesAndProjectsExecutionReceipts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var oracle = new HttpClient();
        var (anchorHeight, expected) = await ReadFinalizedFixtureAsync(oracle, deadline.Token);
        var firstId = expected[0].Cid;
        var secondId = expected[1].Cid;
        const string source = "executed-messages";
        var connection = new NativeConnection
        {
            ["rpcUrl"] = Endpoint,
            ["anchorHeight"] = anchorHeight.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["messageCids"] = secondId + "," + firstId
        };

        var reader = new LotusNativeMessageReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
        Assert.AreEqual(expected[0].GasUsed, first.Result.Records.Single().Fields["gasUsed"]);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(secondId, next.Result.Records.Single().NativeKey);
        Assert.AreEqual(expected[1].GasUsed, next.Result.Records.Single().Fields["gasUsed"]);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "gasUsed", expected[1].GasUsed,
            ["height", "method", "exitCode", "valueAttoFil"], 1, connection, deadline.Token);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(anchorHeight, row.Fields["height"]);
        Assert.AreEqual(expected[1].Method, row.Fields["method"]);
        Assert.AreEqual(expected[1].ExitCode, row.Fields["exitCode"]);
        Assert.AreEqual(expected[1].Value, row.Fields["valueAttoFil"]);
        Assert.IsFalse(row.Fields.ContainsKey("receiptJson"));

        var otherSelection = new NativeConnection(connection) { ["messageCids"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection, deadline.Token);
        Assert.IsTrue(invalidCursor.IsError);
    }

    private static async Task<(long Height, FixtureMessage[] Messages)> ReadFinalizedFixtureAsync(
        HttpClient oracle, CancellationToken cancellationToken)
    {
        var head = await RpcAsync(oracle, "ChainHead", [], cancellationToken);
        var height = head.GetProperty("Height").GetInt64() - 960;
        // The public node prunes old message bodies, so select a recent finalized tipset.
        // Its child block identifies the canonical parent messages and their ordered execution receipts.
        for (var attempt = 0; attempt < 8; attempt++, height--)
        {
            var child = await RpcAsync(oracle, "ChainGetTipSetByHeight", [height, Array.Empty<object>()], cancellationToken);
            height = child.GetProperty("Height").GetInt64();
            var block = child.GetProperty("Cids")[0];
            var messages = await RpcAsync(oracle, "ChainGetParentMessages", [block], cancellationToken);
            var receipts = await RpcAsync(oracle, "ChainGetParentReceipts", [block], cancellationToken);
            Assert.AreEqual(messages.GetArrayLength(), receipts.GetArrayLength());
            var candidates = new List<FixtureMessage>();
            for (var i = 0; i < messages.GetArrayLength(); i++)
            {
                var item = messages[i];
                var body = item.GetProperty("Message");
                var receipt = receipts[i];
                candidates.Add(new FixtureMessage(item.GetProperty("Cid").GetProperty("/").GetString()!,
                    receipt.GetProperty("GasUsed").GetInt64(), receipt.GetProperty("ExitCode").GetInt64(),
                    body.GetProperty("Method").GetInt64(), body.GetProperty("Value").GetString()!));
            }
            var chosen = candidates.Where(message => message.GasUsed > 0)
                .DistinctBy(message => message.GasUsed).Take(2).OrderBy(message => message.Cid, StringComparer.Ordinal).ToArray();
            if (chosen.Length == 2)
            {
                Console.WriteLine($"Filecoin anchor {height} and canonical message CIDs {chosen[0].Cid}, {chosen[1].Cid}");
                return (height, chosen);
            }
        }

        throw new InvalidOperationException("Lotus returned no usable pair of canonical messages in the finalized window.");
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] parameters,
        CancellationToken cancellationToken)
    {
        using var response = await client.PostAsJsonAsync(Endpoint, new
        {
            jsonrpc = "2.0", id = 1, method = "Filecoin." + method, @params = parameters
        }, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        var root = document.RootElement;
        Assert.IsFalse(root.TryGetProperty("error", out var error), error.ValueKind == JsonValueKind.Undefined ? "" : error.GetRawText());
        var result = root.GetProperty("result");
        Assert.AreNotEqual(JsonValueKind.Null, result.ValueKind, method);
        return result.Clone();
    }

    private sealed record FixtureMessage(string Cid, long GasUsed, long ExitCode, long Method, string Value);
}

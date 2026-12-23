using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.RitualOASIS;

/// <summary>Bounded public block reads against the qualified Ritual Chain genesis.</summary>
internal sealed class RitualPublicBlockReader : IDisposable
{
    private readonly HttpClient client;
    private static readonly Uri Endpoint = new("https://rpc.ritualfoundation.org");
    private const string GenesisHash = "0x220f7b8da21377ee959d6bf3dc6397ffb5ec0737c37b08974c08247d0822ba93";
    internal sealed record Observation(long Height, string BlockHash, string Timestamp);

    public RitualPublicBlockReader()
    {
        var handler = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
        handler.UseCookies = false;
        // Keep public deployments direct. Owned development environments may use their configured proxy.
        handler.UseProxy = NativeConnectionGuard.AllowPrivate;
        client = new HttpClient(handler);
    }

    public async Task<IReadOnlyList<Observation>> ReadAsync(IReadOnlyList<long> heights, CancellationToken cancellationToken)
    {
        if (heights.Count is < 1 or > 8 || new HashSet<long>(heights).Count != heights.Count)
            throw new ArgumentException("One to eight unique explicit Ritual heights are required.");
        foreach (var height in heights)
            if (height <= 0) throw new ArgumentException("Ritual heights must be positive.");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        var calls = new List<(string Method, object[] Parameters)>(heights.Count + 2)
        {
            ("eth_chainId", Array.Empty<object>()),
            ("eth_getBlockByNumber", new object[] { "0x0", false })
        };
        foreach (var height in heights)
            calls.Add(("eth_getBlockByNumber", new object[] { $"0x{height:x}", false }));

        using var document = await ReadBatchAsync(calls, token);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() != calls.Count)
            throw new InvalidDataException("Ritual RPC batch response count mismatch.");
        var results = new JsonElement[calls.Count];
        foreach (var envelope in root.EnumerateArray())
        {
            var fields = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in envelope.EnumerateObject())
                if (!fields.Add(field.Name)) throw new InvalidDataException("Duplicate RPC envelope field.");
            if (Encoding.UTF8.GetByteCount(envelope.GetRawText()) > 262144)
                throw new InvalidDataException("Ritual RPC response budget exceeded.");
            var id = envelope.GetProperty("id");
            if (envelope.GetProperty("jsonrpc").GetString() != "2.0" || !id.TryGetInt32(out var responseId) ||
                responseId < 1 || responseId > results.Length || results[responseId - 1].ValueKind != JsonValueKind.Undefined)
                throw new InvalidDataException("Ritual RPC envelope mismatch.");
            if (envelope.TryGetProperty("error", out _))
                throw new InvalidDataException("Ritual RPC returned an error.");
            results[responseId - 1] = envelope.GetProperty("result");
        }

        if (results[0].GetString() != "0x310")
            throw new InvalidDataException("Ritual chain ID 784 is required.");
        var genesis = results[1];
        if (genesis.GetProperty("number").GetString() != "0x0" ||
            genesis.GetProperty("hash").GetString() != GenesisHash)
            throw new InvalidDataException("Ritual genesis identity mismatch.");

        var records = new List<Observation>(heights.Count);
        for (var index = 0; index < heights.Count; index++)
        {
            var height = heights[index];
            var key = $"0x{height:x}";
            var block = results[index + 2];
            var hash = block.GetProperty("hash").GetString();
            var timestamp = block.GetProperty("timestamp").GetString();
            if (block.GetProperty("number").GetString() != key || !Hex(hash, 64) ||
                timestamp == null || timestamp.Length is < 3 or > 18 ||
                !timestamp.StartsWith("0x", StringComparison.Ordinal) ||
                timestamp.AsSpan(2).ContainsAnyExcept("0123456789abcdef") ||
                (timestamp.Length > 3 && timestamp[2] == '0'))
                throw new InvalidDataException($"Ritual returned an invalid block for height {height}.");
            records.Add(new Observation(height, hash!, timestamp));
        }
        return records.AsReadOnly();
    }

    private async Task<JsonDocument> ReadBatchAsync(IReadOnlyList<(string Method, object[] Parameters)> calls, CancellationToken token)
    {
        var payload = JsonSerializer.Serialize(calls.Select((call, index) => new
        {
            jsonrpc = "2.0",
            id = index + 1,
            method = call.Method,
            @params = call.Parameters
        }));

        // Each catalogue read needs a fresh chain check and exact block headers. Send them in one RPC batch.
        using var response = await SendBatchAsync(payload, token);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var bounded = new MemoryStream();
        var buffer = new byte[4096];
        int count;
        while ((count = await body.ReadAsync(buffer, token)) != 0)
        {
            if (bounded.Length + count > 1048576)
                throw new InvalidDataException("Ritual RPC response budget exceeded.");
            bounded.Write(buffer, 0, count);
        }
        bounded.Position = 0;
        return JsonDocument.Parse(bounded, new JsonDocumentOptions { MaxDepth = 32 });
    }

    private async Task<HttpResponseMessage> SendBatchAsync(string payload, CancellationToken token)
    {
        async Task<HttpResponseMessage> SendAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        }

        var response = await SendAsync();
        if (response.StatusCode != HttpStatusCode.TooManyRequests)
            return response;

        var retryAfter = response.Headers.RetryAfter;
        var delay = retryAfter?.Delta ?? (retryAfter?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.FromSeconds(2);
        if (delay > TimeSpan.FromSeconds(12))
            return response;

        response.Dispose();
        await Task.Delay(delay > TimeSpan.Zero ? delay : TimeSpan.FromSeconds(1), token);
        return await SendAsync();
    }

    public void Dispose() => client.Dispose();

    private static bool Hex(string? value, int digits) => value != null && value.Length == digits + 2 &&
        value.StartsWith("0x", StringComparison.Ordinal) && !value.AsSpan(2).ContainsAnyExcept("0123456789abcdef");
}

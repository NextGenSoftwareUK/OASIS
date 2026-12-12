#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.WakuOASIS;

internal sealed record WakuExactStoreMessage(long Timestamp, byte[] Payload, byte[] Metadata)
{
    internal static async Task<WakuExactStoreMessage?> ReadAsync(HttpClient client, string route, string hash,
        string pubsubTopic, string contentTopic, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, route);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType != "application/json")
            throw new InvalidDataException("Waku Store must return a JSON query response.");

        await response.Content.LoadIntoBufferAsync(64 * 1024, token);
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token),
            new JsonDocumentOptions { MaxDepth = 12 });
        var root = RequireObject(document.RootElement);
        var messages = root.GetProperty("messages");
        if (root.GetProperty("statusCode").GetInt32() != 200 ||
            root.TryGetProperty("paginationCursor", out _) || messages.GetArrayLength() > 1)
            throw new InvalidDataException("Waku Store must return one complete exact hash selection.");

        if (messages.GetArrayLength() == 0) return null;

        var entry = RequireObject(messages[0]);
        var message = RequireObject(entry.GetProperty("message"));
        var timestamp = message.GetProperty("timestamp").GetInt64();
        if (entry.GetProperty("messageHash").GetString() != hash ||
            entry.GetProperty("pubsubTopic").GetString() != pubsubTopic ||
            message.GetProperty("contentTopic").GetString() != contentTopic ||
            timestamp <= 0 || message.GetProperty("ephemeral").GetBoolean())
            throw new InvalidDataException("Waku Store returned a message outside the reviewed identity or topic.");

        var payload = message.GetProperty("payload").GetBytesFromBase64();
        var metadata = message.TryGetProperty("meta", out var meta) ? meta.GetBytesFromBase64() : Array.Empty<byte>();
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData(Encoding.UTF8.GetBytes(pubsubTopic));
        digest.AppendData(payload);
        digest.AppendData(Encoding.UTF8.GetBytes(contentTopic));
        digest.AppendData(metadata);
        var timestampBytes = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(timestampBytes, timestamp);
        digest.AppendData(timestampBytes);
        if (!digest.GetHashAndReset().AsSpan().SequenceEqual(Convert.FromHexString(hash.AsSpan(2))))
            throw new InvalidDataException("Waku Store message content does not match the requested hash.");

        return new WakuExactStoreMessage(timestamp, payload, metadata);
    }

    private static JsonElement RequireObject(JsonElement value)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Any(property => !names.Add(property.Name)))
            throw new InvalidDataException("Waku Store must return a unique-field JSON object.");
        return value;
    }
}

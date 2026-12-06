#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS;

/// <summary>Reads native immutable Decentraland scene manifests from a Catalyst content server.</summary>
public sealed class CatalystSceneNativeReader : INativeDataQueryProvider
{
    private const string Source = "scene-manifests";
    private const int MaxEntities = 16;
    public ProviderType NativeDataProviderType => ProviderType.DecentralandOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Endpoint.AbsoluteUri;
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadSceneAsync(client, settings.Ids[0], token);
            return [new NativeDataSource(Source, "immutable Decentraland scene manifests")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the scene manifests source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadSceneAsync(client, settings.Ids[index], token));
            var next = end < settings.Ids.Length ? settings.Scope + ":" + Number(end) : null;
            return new NativeRecordPage(records, next);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit,
            connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                fields, limit, connection, cancellationToken);
        }
        catch (ArgumentException)
        {
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task<NativeRecord> ReadSceneAsync(HttpClient client, string id, CancellationToken token)
    {
        using var response = await client.GetAsync("contents/" + id, token);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(token);
        if (EncodeContentId(bytes) != id)
            throw new InvalidDataException("The Catalyst manifest bytes do not match the supplied content ID.");
        using var payload = JsonDocument.Parse(bytes);
        var scene = payload.RootElement;
        if (scene.GetProperty("type").GetString() != "scene")
            throw new InvalidDataException("The content ID does not identify a Decentraland scene.");
        var metadata = scene.GetProperty("metadata");
        var pointers = scene.GetProperty("pointers");
        var files = scene.GetProperty("content");
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["entityId"] = id, ["entityType"] = "scene",
            ["timestampUnixMilliseconds"] = scene.GetProperty("timestamp").GetInt64(),
            ["parcelCount"] = (long)pointers.GetArrayLength(),
            ["contentCount"] = (long)files.GetArrayLength(),
            ["title"] = OptionalProperty(metadata, "display", "title")!,
            ["baseParcel"] = OptionalProperty(metadata, "scene", "base")!,
            ["parcelsJson"] = pointers.GetRawText(),
            ["contentJson"] = files.GetRawText(),
            ["metadataJson"] = metadata.GetRawText(),
            ["manifestJson"] = scene.GetRawText()
        };
        return new NativeRecord(Source, id, fields);
    }

    private static string? OptionalProperty(JsonElement root, string parent, string field) =>
        root.TryGetProperty(parent, out var item) && item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string EncodeContentId(byte[] content)
    {
        const string alphabet = "abcdefghijklmnopqrstuvwxyz234567";
        // CIDv1, raw codec, SHA-256 multihash, 32-byte digest.
        byte[] cid = [1, 0x55, 0x12, 0x20, .. SHA256.HashData(content)];
        var encoded = new StringBuilder(59).Append('b');
        var buffer = 0;
        var remaining = 0;
        foreach (var value in cid)
        {
            buffer = (buffer << 8) | value;
            remaining += 8;
            while (remaining >= 5)
            {
                remaining -= 5;
                encoded.Append(alphabet[(buffer >> remaining) & 31]);
            }
        }
        if (remaining > 0)
            encoded.Append(alphabet[(buffer << (5 - remaining)) & 31]);
        return encoded.ToString();
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Decentraland scene read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Decentraland scene manifest could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the Decentraland Catalyst content server endpoint and scene content IDs.");
        connection.RequireOnly("endpoint", "entityIds");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Decentraland Catalyst content server endpoint.");

        var input = connection.Require("entityIds");
        if (input.Length > MaxEntities * 62)
            throw new ArgumentException("Supply up to 16 Decentraland scene content IDs.");
        var hashes = input.Split(',', StringSplitOptions.TrimEntries).Select(h => h.ToLowerInvariant()).ToArray();
        if (hashes.Length > MaxEntities || hashes.Any(h => !ValidContentId(h)) || hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
            throw new ArgumentException("Supply distinct comma-separated raw SHA-256 CIDv1 scene IDs.");
        Array.Sort(hashes, StringComparer.Ordinal);
        var root = endpoint.AbsoluteUri.TrimEnd('/');
        if (!endpoint.AbsolutePath.TrimEnd('/').EndsWith("/content", StringComparison.Ordinal))
            root += "/content";
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "|" + string.Join(",", hashes))));
        return new Settings(new Uri(root + "/"), hashes, scope);
    }

    private static bool ValidContentId(string id) => id is { Length: 59 } && id.StartsWith("bafkrei", StringComparison.Ordinal) &&
        id.All(ch => ch is >= 'a' and <= 'z' or >= '2' and <= '7');
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Decentraland cursor does not belong to this scene selection.");
            return offset;
        }
    }
}

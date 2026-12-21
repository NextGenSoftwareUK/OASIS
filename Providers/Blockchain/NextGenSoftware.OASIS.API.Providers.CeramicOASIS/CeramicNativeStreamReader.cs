#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.CeramicOASIS;

/// <summary>Reads string records from the caller’s signed Ceramic stream.</summary>
public sealed class CeramicNativeStreamReader : INativeDataQueryProvider
{
    private const int MaximumKeys = 8;
    public ProviderType NativeDataProviderType => ProviderType.CeramicOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await reader.VerifyAddressAsync(settings.StreamId, token);
            return [new NativeDataSource(settings.StreamId, "Ceramic signed stream string records")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (!string.Equals(sourceName, settings.StreamId, StringComparison.Ordinal) || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the caller's Ceramic stream and a page size from 1 to 1000.");
            await reader.VerifyAddressAsync(settings.StreamId, token);
            var keys = settings.Keys;
            var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { endpoint = settings.Endpoint.AbsoluteUri, settings.StreamId, keys })));
            var start = Offset(continuationToken, scope, keys.Length);
            var end = Math.Min(keys.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var key in keys[start..end])
            {
                var value = await reader.GetAsync(key, token);
                if (value is null)
                    throw new InvalidDataException("The selected Ceramic stream record is missing.");
                records.Add(new NativeRecord(sourceName, key, new Dictionary<string, object>
                {
                    ["name"] = key,
                    ["CeramicKey"] = key,
                    ["CeramicValue"] = value,
                    ["CeramicStreamId"] = settings.StreamId
                }));
            }
            var next = end < keys.Length ? scope + ":" + Number(end) : null;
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

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, StorageServiceKeyValueBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var handler = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
            handler.UseCookies = false;
            using var reader = new StorageServiceKeyValueBackend(settings.Endpoint.AbsoluteUri, settings.Token, "Ceramic storage service", "k",
                handler, maximumResponseBytes: 256 * 1024);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Ceramic key-value read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Ceramic key-value could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide a caller-owned Ceramic signed stream service connection.");
        connection.RequireOnly("serviceUrl", "serviceToken", "streamId", "keys");
        var url = connection.Require("serviceUrl");
        var token = connection.Require("serviceToken");
        var rawKeys = connection.Require("keys");
        var streamId = connection.Require("streamId");
        if (url.Length > 2048 || !Uri.TryCreate(url.TrimEnd('/') + "/", UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Ceramic service base URL.");
        if (token.Length is < 32 or > 256 || token.Any(character => !char.IsAsciiLetterOrDigit(character) &&
            character is not ('-' or '_')))
            throw new NativeConnectionRefusedException("Provide a valid Ceramic storage service token.");
        if (streamId.Length is < 20 or > 150 || streamId[0] != 'k' ||
            streamId[1..].Any(character => character is not (>= 'a' and <= 'z' or >= '0' and <= '9')))
            throw new NativeConnectionRefusedException("Provide the signed Ceramic stream ID in canonical base36.");
        if (rawKeys.Length > 4096)
            throw new NativeConnectionRefusedException("Provide a JSON array of up to eight Ceramic record keys.");
        try
        {
            var keys = JsonSerializer.Deserialize<string[]>(rawKeys);
            if (keys is null || keys.Length is < 1 or > MaximumKeys ||
                keys.Any(key => string.IsNullOrEmpty(key) || Encoding.UTF8.GetByteCount(key) > 512) ||
                keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new NativeConnectionRefusedException("Choose one to eight distinct record keys of at most 512 UTF-8 bytes.");
            Array.Sort(keys, StringComparer.Ordinal);
            return new Settings(endpoint, token, streamId, keys);
        }
        catch (JsonException)
        {
            throw new NativeConnectionRefusedException("Provide Ceramic record keys as a JSON array of strings.");
        }
    }

    private static int Offset(string? cursor, string scope, int keyCount)
    {
        if (cursor is null)
            return 0;
        if (cursor.Length is < 66 or > 69 || !cursor.StartsWith(scope + ":", StringComparison.Ordinal) ||
            !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
            offset <= 0 || offset >= keyCount)
            throw new ArgumentException("The Ceramic cursor does not belong to the current key selection.");
        return offset;
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Token, string StreamId, string[] Keys);
}
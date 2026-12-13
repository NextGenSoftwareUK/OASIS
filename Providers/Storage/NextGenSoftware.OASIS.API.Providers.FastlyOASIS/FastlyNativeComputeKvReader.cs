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

namespace NextGenSoftware.OASIS.API.Providers.FastlyOASIS;

/// <summary>Reads string records from the caller’s Fastly Compute KV service.</summary>
public sealed class FastlyNativeComputeKvReader : INativeDataQueryProvider
{
    private const int MaximumKeys = 8;
    public ProviderType NativeDataProviderType => ProviderType.FastlyOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await reader.VerifyAsync(token);
            return [new NativeDataSource(settings.SourceName, "Fastly Compute KV string records")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (!string.Equals(sourceName, settings.SourceName, StringComparison.Ordinal) || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the caller's Fastly KV source and a page size from 1 to 1000.");
            await reader.VerifyAsync(token);
            var keys = settings.Keys;
            var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { endpoint = settings.Endpoint.AbsoluteUri, settings.SourceName, keys })));
            var start = Offset(continuationToken, scope, keys.Length);
            var end = Math.Min(keys.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var key in keys[start..end])
            {
                var value = await reader.GetAsync(key, token);
                if (value is null)
                    throw new InvalidDataException("The selected Fastly KV record is missing.");
                records.Add(new NativeRecord(sourceName, key, new Dictionary<string, object>
                {
                    ["name"] = key,
                    ["FastlyKey"] = key,
                    ["FastlyValue"] = value,
                    ["FastlyServiceUrl"] = settings.Endpoint.AbsoluteUri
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
        Func<Settings, FastlyComputeKvBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var handler = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
            handler.UseCookies = false;
            using var reader = new FastlyComputeKvBackend(settings.Endpoint, settings.Token, handler, maximumResponseBytes: 128 * 1024);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Fastly key-value read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Fastly key-value could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide a caller-owned Fastly Compute KV service connection.");
        connection.RequireOnly("serviceUrl", "serviceToken", "keys");
        var url = connection.Require("serviceUrl");
        var token = connection.Require("serviceToken");
        var rawKeys = connection.Require("keys");
        if (url.Length > 2048 || !Uri.TryCreate(url.TrimEnd('/') + "/", UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Fastly service base URL.");
        if (token.Length is < 32 or > 256 || token.Any(character => !char.IsAsciiLetterOrDigit(character) &&
            character is not ('-' or '_')))
            throw new NativeConnectionRefusedException("Provide a valid Fastly storage service token.");
        if (rawKeys.Length > 4096)
            throw new NativeConnectionRefusedException("Provide a JSON array of up to eight Fastly record keys.");
        try
        {
            var keys = JsonSerializer.Deserialize<string[]>(rawKeys);
            if (keys is null || keys.Length is < 1 or > MaximumKeys ||
                keys.Any(key => string.IsNullOrEmpty(key) || Encoding.UTF8.GetByteCount(key) > 512) ||
                keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new NativeConnectionRefusedException("Choose one to eight distinct record keys of at most 512 UTF-8 bytes.");
            Array.Sort(keys, StringComparer.Ordinal);
            var identity = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint.AbsoluteUri)));
            return new Settings(endpoint, token, "fastly-compute-kv/" + identity, keys);
        }
        catch (JsonException)
        {
            throw new NativeConnectionRefusedException("Provide Fastly record keys as a JSON array of strings.");
        }
    }

    private static int Offset(string? cursor, string scope, int keyCount)
    {
        if (cursor is null)
            return 0;
        if (cursor.Length is < 66 or > 69 || !cursor.StartsWith(scope + ":", StringComparison.Ordinal) ||
            !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
            offset <= 0 || offset >= keyCount)
            throw new ArgumentException("The Fastly cursor does not belong to the current key selection.");
        return offset;
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Token, string SourceName, string[] Keys);
}
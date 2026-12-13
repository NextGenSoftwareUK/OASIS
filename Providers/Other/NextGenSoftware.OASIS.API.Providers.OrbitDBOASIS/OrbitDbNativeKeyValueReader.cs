#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS;

/// <summary>Reads string records from the caller’s OrbitDB storage service.</summary>
public sealed class OrbitDbNativeKeyValueReader : INativeDataQueryProvider
{
    private const int MaximumKeys = 1000;
    private const int MaximumPageSize = 32;
    public ProviderType NativeDataProviderType => ProviderType.OrbitDBOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await VerifyAddressAsync(reader, settings.Address, token);
            return [new NativeDataSource(settings.Address, "OrbitDB key-value records at the selected prefix")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (!string.Equals(sourceName, settings.Address, StringComparison.Ordinal) || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the caller's OrbitDB address and a page size from 1 to 1000.");
            await VerifyAddressAsync(reader, settings.Address, token);
            var keys = await ReadKeysAsync(reader, settings.Prefix, token);
            var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { endpoint = settings.Endpoint.AbsoluteUri, settings.Address, settings.Prefix, keys })));
            var start = Offset(continuationToken, scope, keys.Length);
            var end = Math.Min(keys.Length, start + Math.Min(pageSize, MaximumPageSize));
            var records = new List<NativeRecord>(end - start);
            foreach (var key in keys[start..end])
            {
                using var response = await reader.GetAsync("kv?key=" + Uri.EscapeDataString(key), token);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentType?.MediaType != "text/plain")
                    throw new InvalidDataException("The OrbitDB service must return a string value.");
                var value = await response.Content.ReadAsStringAsync(token);
                records.Add(new NativeRecord(sourceName, key, new Dictionary<string, object>
                {
                    ["name"] = key,
                    ["OrbitDbKey"] = key,
                    ["OrbitDbValue"] = value,
                    ["OrbitDbAddress"] = settings.Address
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
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            var handler = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
            handler.UseCookies = false;
            using var reader = new HttpClient(handler)
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 128 * 1024
            };
            reader.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The OrbitDB key-value read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested OrbitDB key-value could not be read.");
        }
    }

    private static async Task VerifyAddressAsync(HttpClient client, string address, CancellationToken token)
    {
        using var response = await client.GetAsync("health", token);
        response.EnsureSuccessStatusCode();
        using var data = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (data.RootElement.GetProperty("address").GetString() != address)
            throw new InvalidDataException("The service did not identify the caller-supplied OrbitDB address.");
    }

    private static async Task<string[]> ReadKeysAsync(HttpClient client, string prefix, CancellationToken token)
    {
        using var response = await client.GetAsync("keys?prefix=" + Uri.EscapeDataString(prefix), token);
        response.EnsureSuccessStatusCode();
        var keys = JsonSerializer.Deserialize<string[]>(await response.Content.ReadAsByteArrayAsync(token));
        if (keys is null || keys.Length > MaximumKeys)
            throw new InvalidDataException("Narrow the OrbitDB key prefix to at most 1,000 keys.");
        if (keys.Any(key => key is null || key.Length is < 1 or > 512 || !key.StartsWith(prefix, StringComparison.Ordinal)) ||
            keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
            throw new InvalidDataException("The OrbitDB service returned invalid or duplicate keys.");
        Array.Sort(keys, StringComparer.Ordinal);
        return keys;
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide a caller-owned OrbitDB service connection.");
        connection.RequireOnly("serviceUrl", "serviceToken", "address", "prefix");
        var url = connection.Require("serviceUrl");
        var token = connection.Require("serviceToken");
        var address = connection.Require("address");
        var prefix = connection.Optional("prefix") ?? string.Empty;
        if (url.Length > 2048 || !Uri.TryCreate(url.TrimEnd('/') + "/", UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS OrbitDB service base URL.");
        if (token.Length is < 32 or > 256 || token.Any(character => !char.IsAsciiLetterOrDigit(character) &&
            character is not ('-' or '_')))
            throw new NativeConnectionRefusedException("Provide a valid OrbitDB storage service token.");
        if (!address.StartsWith("/orbitdb/", StringComparison.Ordinal) || address.Length is < 29 or > 120 ||
            !address[9..].All(char.IsAsciiLetterOrDigit) || prefix.Length > 512)
            throw new NativeConnectionRefusedException("Provide a valid OrbitDB database address and key prefix.");
        return new Settings(endpoint, token, address, prefix);
    }

    private static int Offset(string? cursor, string scope, int keyCount)
    {
        if (cursor is null)
            return 0;
        if (cursor.Length is < 66 or > 69 || !cursor.StartsWith(scope + ":", StringComparison.Ordinal) ||
            !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
            offset <= 0 || offset >= keyCount)
            throw new ArgumentException("The OrbitDB cursor does not belong to the current key selection.");
        return offset;
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Token, string Address, string Prefix);
}

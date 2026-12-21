#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.ONION_Protocol;

/// <summary>Reads caller-selected encrypted records from an owned Tor onion storage service.</summary>
public sealed class OnionNativeKeyValueReader : INativeDataQueryProvider
{
    private const string Source = "onion-encrypted-records";
    public ProviderType NativeDataProviderType => ProviderType.OnionOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Origin.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await ReadRecordAsync(reader, settings.Keys[0], token);
            return [new NativeDataSource(Source, "read-only encrypted Tor storage records")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the encrypted Onion record source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Keys.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var key in settings.Keys[start..end])
                records.Add(await ReadRecordAsync(reader, key, token));
            var next = end < settings.Keys.Length ? settings.Scope + ":" + Number(end) : null;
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
        Func<Settings, IKeyValueBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var backend = Open(settings);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, backend, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Onion record read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or CryptographicException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Onion record could not be read.");
        }
    }

    private static PrivateKeyValueBackend Open(Settings settings)
    {
        var rawPort = Environment.GetEnvironmentVariable("OASIS_ONION_IMPORT_SOCKS_PORT") ?? "9050";
        if (!int.TryParse(rawPort, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            throw new InvalidOperationException("A host-owned loopback Tor SOCKS listener is required.");
        var key = Convert.FromBase64String(settings.EncodedKey);
        try
        {
            return OnionOASIS.CreateBackend(settings.Origin.AbsoluteUri, settings.Token, key, "127.0.0.1", port,
                maximumResponseBytes: 256 * 1024);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static async Task<NativeRecord> ReadRecordAsync(IKeyValueBackend backend, string key, CancellationToken token)
    {
        var value = await backend.GetAsync(key, token);
        if (value == null || Encoding.UTF8.GetByteCount(value) > 128 * 1024)
            throw new InvalidDataException("The exact Onion record was absent or exceeds the import budget.");
        return new NativeRecord(Source, key, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = key,
            ["key"] = key,
            ["value"] = value
        });
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Supply an owned Onion storage origin and credentials.");
        connection.RequireOnly("serviceUrl", "serviceToken", "encryptionKey", "keys");
        var address = connection.Require("serviceUrl");
        if (address.Length > 80 || !Uri.TryCreate(address, UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttp || !origin.IsDefaultPort || origin.AbsolutePath != "/" ||
            origin.Query.Length != 0 || origin.Fragment.Length != 0 || origin.UserInfo.Length != 0 ||
            origin.Host.Length != 62 || !origin.Host.EndsWith(".onion", StringComparison.Ordinal) ||
            origin.Host.AsSpan(0, 56).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyz234567") >= 0)
            throw new NativeConnectionRefusedException("Supply one canonical version 3 HTTP Onion service origin.");

        var token = connection.Require("serviceToken");
        if (token.Length > 4096 || token.Any(c => c is < '!' or > '~'))
            throw new NativeConnectionRefusedException("Supply an authorized Onion storage bearer token.");
        var encoded = connection.Require("encryptionKey");
        Span<byte> key = stackalloc byte[32];
        var validKey = encoded.Length == 44 && Convert.TryFromBase64String(encoded, key, out var count) && count == 32;
        CryptographicOperations.ZeroMemory(key);
        if (!validKey)
            throw new NativeConnectionRefusedException("Supply a Base64-encoded 32-byte record key.");

        var raw = connection.Require("keys");
        if (raw.Length > 1200)
            throw new NativeConnectionRefusedException("Supply no more than eight exact record keys.");
        try
        {
            using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 2 });
            var list = doc.RootElement;
            if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 1 or > 8)
                throw new NativeConnectionRefusedException("Supply a JSON array of one to eight exact keys.");
            var keys = list.EnumerateArray().Select(x => x.GetString()).ToArray();
            if (keys.Any(key => key == null || key.Length is < 1 or > 128 ||
                key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('/' or '.' or ':' or '-' or '_'))) ||
                keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new NativeConnectionRefusedException("Supply distinct bounded storage keys using ASCII letters, digits, or / . : - _.");
            var ordered = keys.Select(x => x!).Order(StringComparer.Ordinal).ToArray();
            var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { Origin = origin.AbsoluteUri, Keys = ordered })));
            return new Settings(origin, token, encoded, ordered, scope);
        }
        catch (Exception error) when (error is JsonException ||
            error is InvalidOperationException and not NativeConnectionRefusedException)
        {
            throw new NativeConnectionRefusedException("Supply a JSON array of exact string keys.");
        }
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Origin, string Token, string EncodedKey, string[] Keys, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Keys.Length)
                throw new ArgumentException("The Onion cursor does not belong to this source selection.");
            return offset;
        }
    }
}

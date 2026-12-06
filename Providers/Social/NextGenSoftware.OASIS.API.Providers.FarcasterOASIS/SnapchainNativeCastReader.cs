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

namespace NextGenSoftware.OASIS.API.Providers.FarcasterOASIS;

/// <summary>Reads exact mainnet Farcaster casts from a caller-supplied Snapchain node.</summary>
public sealed class SnapchainNativeCastReader : INativeDataQueryProvider
{
    private const string Source = "casts";
    private const int MaxCasts = 16;
    public ProviderType NativeDataProviderType => ProviderType.FarcasterOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Endpoint.AbsoluteUri + "#" + Number(settings.Fid);
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadCastAsync(client, settings.Fid, settings.Ids[0], token);
            return [new NativeDataSource(Source, "native Farcaster mainnet casts")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the casts source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadCastAsync(client, settings.Fid, settings.Ids[index], token));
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

    private static async Task<NativeRecord> ReadCastAsync(HttpClient client, long fid, string hash, CancellationToken token)
    {
        using var response = await client.GetAsync("v1/castById?fid=" + Number(fid) + "&hash=" + hash, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var cast = document.RootElement;
        var data = cast.GetProperty("data");
        if (!string.Equals(cast.GetProperty("hash").GetString(), hash, StringComparison.OrdinalIgnoreCase) ||
            data.GetProperty("fid").GetInt64() != fid ||
            data.GetProperty("type").GetString() != "MESSAGE_TYPE_CAST_ADD" ||
            data.GetProperty("network").GetString() != "FARCASTER_NETWORK_MAINNET")
            throw new InvalidDataException("Snapchain returned a different cast identity or network.");

        var body = data.GetProperty("castAddBody");
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["fid"] = fid,
            ["castHash"] = hash,
            ["text"] = body.GetProperty("text").GetString()!,
            ["timestampFarcasterSeconds"] = data.GetProperty("timestamp").GetInt64(),
            ["mentionCount"] = (long)body.GetProperty("mentions").GetArrayLength(),
            ["signer"] = cast.GetProperty("signer").GetString()!,
            ["signature"] = cast.GetProperty("signature").GetString()!,
            ["castJson"] = cast.GetRawText()
        };
        return new NativeRecord(Source, Number(fid) + ":" + hash, fields);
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
                MaxResponseContentBufferSize = 256 * 1024
            };
            if (!string.IsNullOrEmpty(settings.ApiKey))
                client.DefaultRequestHeaders.Add("x-api-key", settings.ApiKey);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Farcaster cast read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Farcaster cast could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a Snapchain endpoint, author FID and cast hashes.");
        connection.RequireOnly("endpoint", "fid", "castHashes", "apiKey");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Farcaster Snapchain endpoint.");
        if (!long.TryParse(connection.Require("fid"), NumberStyles.None, CultureInfo.InvariantCulture, out var fid) || fid <= 0)
            throw new ArgumentException("Supply a positive Farcaster author FID.");
        var input = connection.Require("castHashes");
        if (input.Length > MaxCasts * 43)
            throw new ArgumentException("Supply up to 16 Farcaster cast hashes.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxCasts || ids.Any(id => !IsCastHash(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 20-byte Farcaster cast hashes.");
        Array.Sort(ids, StringComparer.Ordinal);
        var root = endpoint.AbsoluteUri.TrimEnd('/') + "/";
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "|" + Number(fid) + "|" + string.Join(",", ids))));
        return new Settings(new Uri(root), fid, connection.Optional("apiKey"), ids, scope);
    }

    private static bool IsCastHash(string value) => value.Length == 42 && value.StartsWith("0x", StringComparison.Ordinal) &&
        value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, long Fid, string? ApiKey, string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Snapchain cursor does not belong to this cast selection.");
            return offset;
        }
    }
}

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

namespace NextGenSoftware.OASIS.API.Providers.PolybaseOASIS;

/// <summary>Reads the named collection from a caller-owned Polybase v0 node.</summary>
public sealed class PolybaseNativeDataReader : INativeDataQueryProvider
{
    public ProviderType NativeDataProviderType => ProviderType.PolybaseOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Endpoint.AbsoluteUri + settings.CollectionPath;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadPageAsync(settings, client, null, 1, token);
            return [new NativeDataSource(settings.Collection, "Polybase collection")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, (settings, client, token) =>
        {
            if (sourceName != settings.Collection || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the supplied collection and a page size from 1 to 1000.");
            return ReadPageAsync(settings, client, continuationToken, pageSize, token);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)],
            fields, limit, connection, cancellationToken);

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

    private static async Task<NativeRecordPage> ReadPageAsync(Settings settings, HttpClient client,
        string? continuationToken, int pageSize, CancellationToken cancellationToken)
    {
        var after = settings.ReadAfter(continuationToken);
        var path = settings.CollectionPath + "?limit=" + pageSize.ToString(CultureInfo.InvariantCulture);
        if (after != null)
            path += "&after=" + Uri.EscapeDataString(after);

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (settings.ReadSignature != null)
            request.Headers.Add("X-Polybase-Signature", settings.ReadSignature);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        var envelope = document.RootElement;
        var data = envelope.GetProperty("data");
        if (data.GetArrayLength() > pageSize)
            throw new InvalidDataException("The Polybase result exceeded the requested page size.");

        var records = new List<NativeRecord>();
        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in data.EnumerateArray())
        {
            var record = item.GetProperty("data");
            var key = record.GetProperty("id").GetString();
            if (string.IsNullOrWhiteSpace(key) || !identities.Add(key))
                throw new InvalidDataException("The Polybase result contains an empty or duplicate record ID.");
            var fields = record.EnumerateObject().ToDictionary(p => p.Name, p => Value(p.Value), StringComparer.Ordinal);
            records.Add(new NativeRecord(settings.Collection, key, fields));
        }

        if (records.Count < pageSize)
            return new NativeRecordPage(records, null);
        var cursor = envelope.GetProperty("cursor").GetProperty("after").GetString();
        if (string.IsNullOrEmpty(cursor) || cursor.Length > 4096 || cursor == after)
            throw new InvalidDataException("The Polybase cursor was missing or did not advance.");
        return new NativeRecordPage(records, settings.Scope + ":" + cursor);
    }

    private static object Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null!,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
        _ => value.GetRawText()
    };

    private static async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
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
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Polybase collection read timed out.");
        }
        catch (Exception error) when (error is HttpRequestException or InvalidDataException or IOException
            or JsonException or ArgumentException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Polybase collection could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a Polybase node endpoint and collection ID.");
        connection.RequireOnly("endpoint", "collectionId", "readSignature");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Polybase v0 endpoint.");
        var collection = connection.Require("collectionId");
        if (collection.Length > 512 || collection.Split('/').Any(p => p is "" or "." or "..") ||
            collection.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('/' or '_' or '-' or '.' or ':')))
            throw new ArgumentException("Provide a valid Polybase collection ID.");
        var root = endpoint.AbsoluteUri.TrimEnd('/');
        if (!endpoint.AbsolutePath.TrimEnd('/').EndsWith("/v0", StringComparison.Ordinal))
            root += "/v0";
        var normalized = new Uri(root + "/");
        var path = "collections/" + Uri.EscapeDataString(collection) + "/records";
        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized.AbsoluteUri + path)));
        return new Settings(normalized, collection, path, connection.Optional("readSignature"), identity);
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Collection, string CollectionPath, string? ReadSignature, string Scope)
    {
        internal string? ReadAfter(string? continuation)
        {
            if (continuation == null)
                return null;
            if (continuation.Length is < 66 or > 4161 || !continuation.StartsWith(Scope + ":", StringComparison.Ordinal))
                throw new ArgumentException("The continuation token does not belong to this Polybase collection.");
            return continuation[65..];
        }
    }
}

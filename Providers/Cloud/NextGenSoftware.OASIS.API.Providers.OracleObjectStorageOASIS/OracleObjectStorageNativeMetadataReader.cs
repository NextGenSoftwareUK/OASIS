#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.OracleObjectStorageOASIS;

/// <summary>Reads exact public OCI Object Storage metadata from caller-selected buckets.</summary>
public sealed class OracleObjectStorageNativeMetadataReader : INativeDataQueryProvider
{
    public ProviderType NativeDataProviderType => ProviderType.OracleObjectStorageOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            foreach (var key in settings.Keys)
                if (await ReadObjectAsync(reader, settings, key, token) is not null)
                    return [new NativeDataSource(settings.Source, "public OCI Object Storage metadata")];
            return Array.Empty<NativeDataSource>();
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != settings.Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the public OCI bucket source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var records = new List<NativeRecord>(Math.Min(pageSize, settings.Keys.Length - start));
            var offset = start;
            while (offset < settings.Keys.Length && records.Count < pageSize)
            {
                var match = await ReadObjectAsync(reader, settings, settings.Keys[offset], token);
                if (match is not null)
                    records.Add(match);
                offset++;
            }
            var next = offset < settings.Keys.Length ? settings.Scope + ":" + Number(offset) : null;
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
            using var reader = OracleObjectStoragePublicMetadataQuerySource.ObjectMetadataBackend.CreateReadClient();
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The OCI object metadata read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested OCI object metadata could not be read.");
        }
    }

    private static Task<NativeRecord?> ReadObjectAsync(HttpClient client, Settings settings, string key, CancellationToken token) =>
        OracleObjectStoragePublicMetadataQuerySource.ObjectMetadataBackend.ReadNativeMetadataAsync(client,
            new Uri(settings.Endpoint, Uri.EscapeDataString(key)), settings.Source, key,
            "Oracle Object Storage public object", "OciObjectKey", token);

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide a public OCI bucket and exact object keys.");
        connection.RequireOnly("region", "namespace", "bucket", "keys");
        var region = connection.Require("region").ToLowerInvariant();
        var account = connection.Require("namespace");
        var bucket = connection.Require("bucket");
        var raw = connection.Require("keys");
        if (region.Length is < 5 or > 32 || !char.IsAsciiLetterLower(region[0]) ||
            region.Any(character => !(char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-')) ||
            region.EndsWith('-') || region.Contains("--", StringComparison.Ordinal))
            throw new NativeConnectionRefusedException("Provide a commercial OCI region name.");
        if (account.Length is < 1 or > 64 || account.Any(character => !char.IsAsciiLetterOrDigit(character)) ||
            bucket.Length is < 1 or > 100 || bucket is "." or ".." ||
            bucket.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-' or '_')))
            throw new NativeConnectionRefusedException("Provide a valid OCI namespace and bucket name.");
        if (raw.Length > 8192)
            throw new NativeConnectionRefusedException("Provide up to eight OCI object keys.");
        try
        {
            var keys = JsonSerializer.Deserialize<string[]>(raw);
            if (keys is null || keys.Length is < 1 or > 8 || keys.Any(key =>
                key is null || key.Length == 0 || key is "." or ".." || key.Any(char.IsControl) ||
                Encoding.UTF8.GetByteCount(key) > 1024) ||
                keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new NativeConnectionRefusedException("Choose distinct OCI object keys of at most 1,024 UTF-8 bytes.");
            Array.Sort(keys, StringComparer.Ordinal);
            var source = $"objectstorage.{region}.oraclecloud.com/n/{account}/b/{bucket}/o";
            var endpoint = new Uri($"https://{source}/");
            var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { source, keys })));
            return new Settings(endpoint, source, keys, scope);
        }
        catch (JsonException)
        {
            throw new NativeConnectionRefusedException("Provide OCI object keys as a JSON array of strings.");
        }
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Source, string[] Keys, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Keys.Length)
                throw new ArgumentException("The OCI bucket cursor does not belong to this source selection.");
            return offset;
        }
    }
}

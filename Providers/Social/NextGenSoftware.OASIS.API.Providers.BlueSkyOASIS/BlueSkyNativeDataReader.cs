#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.BlueSkyOASIS;

/// <summary>Imports and virtually maps public AT Protocol records from a caller-selected repository and collection.</summary>
public sealed class BlueSkyNativeDataReader : INativeDataQueryProvider
{
    private const int PageLimit = 100;
    private static readonly Regex RepositoryId = new(@"\Adid:(?:plc:[a-z2-7]{24}|web:[A-Za-z0-9][A-Za-z0-9._:%-]{0,254})\z", RegexOptions.CultureInvariant);
    private static readonly Regex CollectionId = new(@"\A(?:[A-Za-z][A-Za-z0-9-]*\.){2,}[A-Za-z][A-Za-z0-9]*\z", RegexOptions.CultureInvariant);
    private static readonly Regex RecordKey = new(@"\A[A-Za-z0-9._~:-]{1,512}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.BlueSkyOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => "at://" + Settings.Capture(connection).Repository;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadPageAsync(settings, client, null, 1, token);
            return [new NativeDataSource(settings.Collection, "AT Protocol repository records")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, (settings, client, token) =>
        {
            if (sourceName != settings.Collection || pageSize is < 1 or > 1000 ||
                continuationToken is { Length: > 2048 })
                throw new ArgumentException("Select the configured collection, a valid cursor, and a page size from 1 to 1000.");
            return ReadPageAsync(settings, client, continuationToken, Math.Min(pageSize, PageLimit), token);
        }, cancellationToken);

    private static async Task<NativeRecordPage> ReadPageAsync(Settings settings, HttpClient client, string? cursor,
        int limit, CancellationToken token)
    {
        var route = "xrpc/com.atproto.repo.listRecords?" +
            AtProtoRepoKeyValueBackend.ListRecordsQuery(settings.Repository, settings.Collection, cursor, limit);
        using var response = await client.GetAsync(route, token);
        response.EnsureSuccessStatusCode();
        using var raw = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = raw.RootElement;
        var records = root.GetProperty("records");
        if (records.GetArrayLength() > limit)
            throw new InvalidDataException("The PDS returned more records than requested.");

        var current = new List<NativeRecord>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var prefix = $"at://{settings.Repository}/{settings.Collection}/";
        foreach (var entry in records.EnumerateArray())
        {
            var uri = entry.GetProperty("uri").GetString();
            var cid = entry.GetProperty("cid").GetString();
            var value = entry.GetProperty("value");
            if (uri == null || !uri.StartsWith(prefix, StringComparison.Ordinal) || !seen.Add(uri) ||
                uri[prefix.Length..] is "." or ".." || !RecordKey.IsMatch(uri[prefix.Length..]) ||
                string.IsNullOrWhiteSpace(cid) || cid.Length > 128 || value.ValueKind != JsonValueKind.Object ||
                (value.TryGetProperty("$type", out var declared) && declared.GetString() != settings.Collection))
                throw new InvalidDataException("The PDS returned an unexpected repository record identity.");

            var fields = value.EnumerateObject().ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
            fields["$recordUri"] = uri;
            fields["$recordCid"] = cid;
            current.Add(new NativeRecord(settings.Collection, uri, fields));
        }

        var continuation = root.TryGetProperty("cursor", out var next) ? next.GetString() : null;
        if (continuation is { Length: > 2048 } || (continuation != null && continuation == cursor))
            throw new InvalidDataException("The PDS returned an invalid or repeated cursor.");
        return new NativeRecordPage(current, string.IsNullOrEmpty(continuation) ? null : continuation);
    }

    private static object ToField(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDouble(out var real) && double.IsFinite(real) => real,
        JsonValueKind.Null => null!,
        _ => value.Clone()
    };

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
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

    private static async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 4 * 1024 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The AT Protocol repo read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The AT Protocol repository collection could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Repository, string Collection)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS AT Protocol PDS origin.");

            var repository = connection.Require("repoDid");
            var collection = connection.Require("collection");
            if (!RepositoryId.IsMatch(repository) || collection.Length > 317 || !CollectionId.IsMatch(collection))
                throw new ArgumentException("Provide a repository DID and a valid AT Protocol collection name.");
            return new Settings(endpoint, repository, collection);
        }
    }
}

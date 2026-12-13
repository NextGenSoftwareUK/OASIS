#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS;

/// <summary>Imports and virtually maps application records from a caller-selected Algolia index.</summary>
public sealed class AlgoliaNativeDataReader : INativeDataQueryProvider
{
    private const int PageLimit = 100;
    private static readonly AlgoliaHackerNewsReader HackerNews = new();
    private static readonly Regex AppId = new(@"\A[A-Za-z0-9]{4,32}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.AlgoliaOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => connection?.ContainsKey("storyIds") == true
        ? HackerNews.DescribeNativeConnection(connection)
        : "algolia:" + Settings.Capture(connection).ApplicationId;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        connection?.ContainsKey("storyIds") == true
        ? HackerNews.ListNativeDataSourcesAsync(connection, cancellationToken)
        : ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadPageAsync(settings, client, null, 1, token);
            return [new NativeDataSource(settings.Index, "Algolia index records")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        connection?.ContainsKey("storyIds") == true
        ? HackerNews.ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken)
        : ReadAsync(connection, (settings, client, token) =>
        {
            if (sourceName != settings.Index || pageSize is < 1 or > 1000 ||
                continuationToken is { Length: > 4096 })
                throw new ArgumentException("Select the configured index, a valid cursor, and a page size from 1 to 1000.");
            return ReadPageAsync(settings, client, continuationToken, Math.Min(pageSize, PageLimit), token);
        }, cancellationToken);

    private static async Task<NativeRecordPage> ReadPageAsync(Settings settings, HttpClient client, string? cursor,
        int limit, CancellationToken token)
    {
        var route = "1/indexes/" + Uri.EscapeDataString(settings.Index) + "/browse";
        object parameters = cursor == null ? new { hitsPerPage = limit } : new { cursor };
        using var response = await client.PostAsJsonAsync(route, parameters, token);
        response.EnsureSuccessStatusCode();
        using var raw = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = raw.RootElement;
        var hits = root.GetProperty("hits");
        if (hits.GetArrayLength() > limit)
            throw new InvalidDataException("Keep the Algolia page size unchanged while using a browse cursor.");

        var result = new List<NativeRecord>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var hit in hits.EnumerateArray())
        {
            var id = hit.GetProperty("objectID").GetString();
            if (string.IsNullOrEmpty(id) || id.Length > 1024 || !seen.Add(id))
                throw new InvalidDataException("The Algolia response contained an invalid or duplicate object ID.");
            var fields = hit.EnumerateObject().ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
            result.Add(new NativeRecord(settings.Index, id, fields));
        }

        var continuation = root.TryGetProperty("cursor", out var next) ? next.GetString() : null;
        if (continuation is { Length: > 4096 } || (continuation != null && continuation == cursor))
            throw new InvalidDataException("Algolia returned an invalid or repeated browse cursor.");
        return new NativeRecordPage(result, string.IsNullOrEmpty(continuation) ? null : continuation);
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
                BaseAddress = new Uri("https://" + settings.ApplicationId + ".algolia.net/"),
                MaxResponseContentBufferSize = 4 * 1024 * 1024
            };
            client.DefaultRequestHeaders.Add("X-Algolia-Application-Id", settings.ApplicationId);
            client.DefaultRequestHeaders.Add("X-Algolia-API-Key", settings.ApiKey);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Algolia browse read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The application index could not be browsed. Check the index name and browse permission.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string ApplicationId, string Index, string ApiKey)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            var application = connection.Require("applicationId");
            var index = connection.Require("indexName");
            var key = connection.Require("apiKey");
            if (!AppId.IsMatch(application) || index.Length is < 1 or > 256 ||
                index is "." or ".." || index.Any(character => char.IsControl(character) || character == '/' || character == '\\') ||
                key.Length is < 1 or > 1024 || key.Any(char.IsControl))
                throw new ArgumentException("Provide an Algolia application ID, an index name, and a browse key.");
            return new Settings(application, index, key);
        }
    }
}

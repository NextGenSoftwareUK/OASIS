#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.MarqoOASIS;

/// <summary>Reads exact application documents from a caller-selected Marqo index.</summary>
public sealed class MarqoNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumIds = 64;
    private static readonly Regex IndexPattern = new(@"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,127}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.MarqoOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Settings.Capture(connection).Endpoint.GetLeftPart(UriPartial.Authority);

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadDocumentAsync(client, settings.Index, settings.Ids[0], token);
            return [new NativeDataSource(settings.Index, "Marqo index documents")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != settings.Index || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the configured index and a page size from 1 to 1000.");

            var offset = 0;
            if (continuationToken != null)
            {
                offset = Array.BinarySearch(settings.Ids, continuationToken, StringComparer.Ordinal) + 1;
                if (offset <= 0)
                    throw new ArgumentException("Invalid Marqo document cursor.");
            }

            var records = new List<NativeRecord>();
            while (offset < settings.Ids.Length && records.Count < Math.Min(pageSize, 4))
                records.Add(await ReadDocumentAsync(client, settings.Index, settings.Ids[offset++], token));

            return new NativeRecordPage(records, offset < settings.Ids.Length ? settings.Ids[offset - 1] : null);
        }, cancellationToken);

    private static async Task<NativeRecord> ReadDocumentAsync(HttpClient client, string index, string id,
        CancellationToken token)
    {
        var path = $"indexes/{index}/documents/{Uri.EscapeDataString(id)}";
        using var response = await client.GetAsync(path, token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var document = body.RootElement;
        if (!string.Equals(document.GetProperty("_id").GetString(), id, StringComparison.Ordinal))
            throw new InvalidDataException("Marqo did not return the requested document.");

        var fields = document.EnumerateObject()
            .ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
        return new NativeRecord(index, id, fields);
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

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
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
            if (settings.ApiKey != null)
                client.DefaultRequestHeaders.Add("x-api-key", settings.ApiKey);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Marqo document read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Marqo document could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Index, string[] Ids, string? ApiKey)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 ||
                endpoint.Query.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Marqo index endpoint.");

            var index = connection.Require("indexName");
            var input = connection.Require("documentIds");
            if (!IndexPattern.IsMatch(index) || index.Equals("oasis_kv", StringComparison.OrdinalIgnoreCase) ||
                input.Length > MaximumIds * 1024)
                throw new ArgumentException("Provide an application index and a bounded JSON array of document IDs.");

            var ids = JsonSerializer.Deserialize<string[]>(input);
            if (ids == null || ids.Length is < 1 or > MaximumIds || ids.Any(id => !ValidId(id)) ||
                ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                throw new ArgumentException("Provide one to 64 distinct Marqo document IDs.");

            var key = connection.Optional("apiKey");
            if (key != null && (endpoint.Scheme != "https" || key.Length > 4096 || key.Any(char.IsControl)))
                throw new NativeConnectionRefusedException("Marqo API keys require an HTTPS endpoint.");

            Array.Sort(ids, StringComparer.Ordinal);
            return new Settings(new Uri(endpoint.AbsoluteUri.TrimEnd('/') + "/"), index, ids, key);
        }

        private static bool ValidId(string? id) =>
            !string.IsNullOrWhiteSpace(id) && id is not ("." or "..") &&
            Encoding.UTF8.GetByteCount(id) <= 512 && !id.Any(c => char.IsControl(c) || c is '/' or '\\' or '%');
    }
}

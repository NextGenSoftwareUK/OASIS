#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.DruidOASIS;

/// <summary>Imports and virtually maps uniquely keyed rows in a bounded Druid datasource interval.</summary>
public sealed class DruidNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumRows = 1000;
    private static readonly Regex Identifier = new(@"\A[A-Za-z_][A-Za-z0-9_-]{0,127}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.DruidOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Settings.Capture(connection).Endpoint.GetLeftPart(UriPartial.Authority);

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            using var rows = await ReadRowsAsync(settings, client, 1, token);
            if (rows.RootElement.GetArrayLength() > 0)
                _ = ReadKey(rows.RootElement[0], settings.KeyColumn);
            return [new NativeDataSource(settings.Datasource, "Druid datasource interval")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != settings.Datasource || pageSize is < 1 or > 1000 ||
                continuationToken is { Length: < 1 or > 512 })
                throw new ArgumentException("Select the configured datasource, a valid continuation key and a page size from 1 to 1000.");
            using var rows = await ReadRowsAsync(settings, client, MaximumRows + 1, token);
            if (rows.RootElement.GetArrayLength() > MaximumRows)
                throw new InvalidDataException("Select an interval with at most 1,000 Druid rows.");

            var keyedRows = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var row in rows.RootElement.EnumerateArray())
                if (!keyedRows.TryAdd(ReadKey(row, settings.KeyColumn), row))
                    throw new InvalidDataException("The Druid application key column contains duplicates in the interval.");

            var subsequent = keyedRows.Where(row => StringComparer.Ordinal.Compare(row.Key, continuationToken) > 0).ToArray();
            var records = subsequent.Take(pageSize)
                .Select(row => new NativeRecord(sourceName, row.Key,
                    row.Value.EnumerateObject().ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal)))
                .ToArray();
            return new NativeRecordPage(records, records.Length < subsequent.Length ? records[^1].NativeKey : null);
        }, cancellationToken);

    private static async Task<JsonDocument> ReadRowsAsync(Settings settings, HttpClient client, int limit, CancellationToken token)
    {
        var query = FormattableString.Invariant(
            $"SELECT * FROM \"druid\".\"{settings.Datasource}\" WHERE \"__time\" >= TIME_PARSE(?) AND \"__time\" < TIME_PARSE(?) LIMIT {limit}");
        using var request = DruidKeyValueBackend.CreateSqlRequest(query, [settings.Start, settings.End]);
        using var response = await client.PostAsync("druid/v2/sql", request, token);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
    }

    private static string ReadKey(JsonElement row, string column)
    {
        if (!row.TryGetProperty(column, out var key))
            throw new InvalidDataException("The configured Druid application key column is missing.");
        var identity = key.ValueKind switch
        {
            JsonValueKind.String => key.GetString(),
            JsonValueKind.Number when key.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
            _ => null
        };
        return identity is { Length: >= 1 and <= 512 } ? identity
            : throw new InvalidDataException("Choose a unique string or BIGINT application key column.");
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
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            if (settings.Token != null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Druid interval read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Druid datasource, key column, or interval could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Datasource, string KeyColumn, string Start, string End, string? Token)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Druid Router origin.");
            var datasource = connection.Require("datasource");
            var keyColumn = connection.Require("keyColumn");
            if (!Identifier.IsMatch(datasource) || !Identifier.IsMatch(keyColumn) ||
                string.Equals(datasource, "oasis_kv", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Provide an application datasource and a valid key column name.");

            var start = ParseTime(connection.Require("startUtc"));
            var end = ParseTime(connection.Require("endUtc"));
            if (end <= start || end - start > TimeSpan.FromDays(31))
                throw new ArgumentException("Provide an ascending UTC interval of at most 31 days.");
            return new Settings(endpoint, datasource, keyColumn, start.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
                end.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture), connection.Optional("apiToken"));
        }

        private static DateTime ParseTime(string input)
        {
            string[] formats = ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFF'Z'"];
            if (!DateTime.TryParseExact(input, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
                throw new ArgumentException("Use a UTC timestamp ending in Z with at most millisecond precision.");
            return time;
        }
    }
}

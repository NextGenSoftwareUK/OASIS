#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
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

namespace NextGenSoftware.OASIS.API.Providers.PinotOASIS;

/// <summary>Imports and virtually maps uniquely keyed rows from a bounded Apache Pinot table.</summary>
public sealed class PinotNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumRows = 1000;
    private static readonly Regex Identifier = new(@"\A[A-Za-z_][A-Za-z0-9_-]{0,127}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.PinotOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Settings.Capture(connection).Endpoint.GetLeftPart(UriPartial.Authority);

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadRowsAsync(settings, client, 1, token);
            return [new NativeDataSource(settings.Table, "Pinot application table")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != settings.Table || pageSize is < 1 or > 1000 ||
                continuationToken is { Length: < 1 or > 512 })
                throw new ArgumentException("Select the configured table, a valid continuation key and a page size from 1 to 1000.");

            var rows = await ReadRowsAsync(settings, client, MaximumRows + 1, token);
            if (rows.Count > MaximumRows)
                throw new InvalidDataException("Select a Pinot table with at most 1,000 rows.");

            var keyedRows = new SortedDictionary<string, NativeRecord>(StringComparer.Ordinal);
            foreach (var record in rows)
                if (!keyedRows.TryAdd(record.NativeKey, record))
                    throw new InvalidDataException("The Pinot application key column contains duplicates.");

            var subsequent = keyedRows.Where(row => StringComparer.Ordinal.Compare(row.Key, continuationToken) > 0).ToArray();
            var records = subsequent.Take(pageSize).Select(row => row.Value).ToArray();
            return new NativeRecordPage(records, records.Length < subsequent.Length ? records[^1].NativeKey : null);
        }, cancellationToken);

    private static async Task<IReadOnlyList<NativeRecord>> ReadRowsAsync(Settings settings, HttpClient client,
        int limit, CancellationToken token)
    {
        var sql = FormattableString.Invariant($"SELECT * FROM \"{settings.Table}\" LIMIT {limit}");
        using var response = await client.PostAsJsonAsync("query/sql", new { sql, queryOptions = "enableNullHandling=true" }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = document.RootElement;
        if (root.GetProperty("exceptions").GetArrayLength() != 0 ||
            root.GetProperty("numServersQueried").GetInt32() != root.GetProperty("numServersResponded").GetInt32())
            throw new InvalidDataException("The Pinot broker returned an incomplete result.");

        var table = root.GetProperty("resultTable");
        var names = table.GetProperty("dataSchema").GetProperty("columnNames").EnumerateArray()
            .Select(name => name.GetString() ?? throw new InvalidDataException("Pinot returned an unnamed column."))
            .ToArray();
        var keyIndex = Array.IndexOf(names, settings.KeyColumn);
        if (keyIndex < 0 || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            throw new InvalidDataException("The configured Pinot key column is missing or the result has duplicate column names.");

        var rows = new List<NativeRecord>();
        foreach (var row in table.GetProperty("rows").EnumerateArray())
        {
            if (row.GetArrayLength() != names.Length)
                throw new InvalidDataException("A Pinot row does not match its declared schema.");
            var key = ReadKey(row[keyIndex]);
            var fields = names.Select((name, index) => (name, value: ToField(row[index])))
                .ToDictionary(field => field.name, field => field.value, StringComparer.Ordinal);
            rows.Add(new NativeRecord(settings.Table, key, fields));
        }
        return rows;
    }

    private static string ReadKey(JsonElement key)
    {
        var identity = key.ValueKind switch
        {
            JsonValueKind.String => key.GetString(),
            JsonValueKind.Number when key.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
            _ => null
        };
        return identity is { Length: >= 1 and <= 512 } ? identity
            : throw new InvalidDataException("Choose a unique string or integral application key column.");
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Pinot broker read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Pinot table and key column could not be read completely.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Table, string KeyColumn, string? Token)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Pinot broker origin.");
            var table = connection.Require("table");
            var keyColumn = connection.Require("keyColumn");
            if (!Identifier.IsMatch(table) || !Identifier.IsMatch(keyColumn) ||
                string.Equals(table, "oasis_kv", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Provide an application table and a valid key column name.");

            return new Settings(endpoint, table, keyColumn, connection.Optional("apiToken"));
        }
    }
}

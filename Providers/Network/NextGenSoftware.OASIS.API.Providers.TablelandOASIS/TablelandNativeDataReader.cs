#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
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

namespace NextGenSoftware.OASIS.API.Providers.TablelandOASIS;

/// <summary>Imports and virtually maps rows in an explicit application table through a Tableland validator.</summary>
public sealed class TablelandNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumRows = 1000;
    private static readonly Regex ColumnName = new(@"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.TablelandOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        "eip155:" + Settings.Capture(connection).Chain.ToString(CultureInfo.InvariantCulture);

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            using var rows = await ReadRowsAsync(settings, client, 1, token);
            if (rows.RootElement.GetArrayLength() > 0)
                _ = NativeKey(rows.RootElement[0], settings.KeyColumn);
            return [new NativeDataSource(settings.Table, "Tableland application table")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != settings.Table || pageSize is < 1 or > 1000 ||
                continuationToken is { Length: < 1 or > 512 })
                throw new ArgumentException("Select the configured table, a valid cursor and a page size from 1 to 1000.");
            using var data = await ReadRowsAsync(settings, client, MaximumRows + 1, token);
            if (data.RootElement.GetArrayLength() > MaximumRows)
                throw new InvalidDataException("Select an application table with at most 1,000 rows.");

            var rows = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var row in data.RootElement.EnumerateArray())
                if (!rows.TryAdd(NativeKey(row, settings.KeyColumn), row))
                    throw new InvalidDataException("The selected Tableland key column contains duplicate values.");
            var subsequent = rows.Where(row => StringComparer.Ordinal.Compare(row.Key, continuationToken) > 0).ToArray();
            var records = subsequent.Take(pageSize).Select(row => new NativeRecord(sourceName, row.Key,
                row.Value.EnumerateObject().ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal)))
                .ToArray();
            return new NativeRecordPage(records, records.Length < subsequent.Length ? records[^1].NativeKey : null);
        }, cancellationToken);

    private static async Task<JsonDocument> ReadRowsAsync(Settings settings, HttpClient client, int limit, CancellationToken token)
    {
        var sql = FormattableString.Invariant($"SELECT * FROM {settings.Table} LIMIT {limit}");
        using var response = await client.GetAsync(TablelandKeyValueBackend.QueryPath(sql), token);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
    }

    private static string NativeKey(JsonElement row, string column)
    {
        if (!row.TryGetProperty(column, out var key))
            throw new InvalidDataException("The Tableland key column is missing.");
        var value = key.ValueKind switch
        {
            JsonValueKind.String => key.GetString(),
            JsonValueKind.Number when key.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
            _ => null
        };
        return value is { Length: >= 1 and <= 512 } ? value :
            throw new InvalidDataException("The Tableland key column must have nonempty string or signed integer values.");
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Tableland application table read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Tableland application table or key column could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, long Chain, string Table, string KeyColumn)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Tableland validator origin.");
            if (!long.TryParse(connection.Require("chainId"), NumberStyles.None, CultureInfo.InvariantCulture, out var chain) || chain < 1)
                throw new ArgumentException("Provide the Tableland table's decimal chain ID.");
            var table = connection.Require("tableName");
            var key = connection.Require("keyColumn");
            if (table.Length > 192 || !ColumnName.IsMatch(key))
                throw new ArgumentException("Provide a fully qualified Tableland table name and a valid key column.");
            _ = TablelandKeyValueBackend.ParseTableName(table, chain);
            return new Settings(endpoint, chain, table, key);
        }
    }
}
